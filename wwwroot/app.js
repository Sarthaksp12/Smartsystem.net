(() => {
    "use strict";

    const acceptedExtensions = new Set([".mp4", ".mov", ".m4a", ".mp3", ".wav"]);
    const maxFileSizeBytes = 150 * 1024 * 1024;
    const recentStorageKey = "smart-transcription-recent";
    const state = {
        file: null,
        mediaUrl: null,
        mediaTranscriptId: null,
        activeMediaTranscriptId: null,
        transcript: null,
        pollTimer: null
    };

    const elements = {
        dropZone: document.querySelector("#drop-zone"),
        fileInput: document.querySelector("#file-input"),
        filePrompt: document.querySelector("#file-prompt"),
        fileDetails: document.querySelector("#file-details"),
        browseButton: document.querySelector("#browse-button"),
        uploadButton: document.querySelector("#upload-button"),
        progress: document.querySelector("#upload-progress"),
        progressMessage: document.querySelector("#progress-message"),
        progressValue: document.querySelector("#progress-value"),
        progressBar: document.querySelector("#progress-bar"),
        notice: document.querySelector("#notice"),
        lookupForm: document.querySelector("#lookup-form"),
        transcriptId: document.querySelector("#transcript-id"),
        recentList: document.querySelector("#recent-list"),
        workspace: document.querySelector("#workspace"),
        title: document.querySelector("#transcript-title"),
        fileName: document.querySelector("#transcript-file"),
        status: document.querySelector("#transcript-status"),
        processingMessage: document.querySelector("#processing-message"),
        processingTitle: document.querySelector("#processing-title"),
        processingDetail: document.querySelector("#processing-detail"),
        exportButton: document.querySelector("#export-button"),
        video: document.querySelector("#video-player"),
        audio: document.querySelector("#audio-player"),
        mediaHint: document.querySelector("#media-hint"),
        speakerCount: document.querySelector("#speaker-count"),
        speakerList: document.querySelector("#speaker-list"),
        search: document.querySelector("#segment-search"),
        segments: document.querySelector("#segments-list"),
        segmentCount: document.querySelector("#segment-count")
    };

    function showNotice(message, kind = "info") {
        elements.notice.textContent = message;
        elements.notice.className = `notice ${kind}`;
        elements.notice.hidden = !message;
    }

    function hideNotice() {
        elements.notice.hidden = true;
        elements.notice.textContent = "";
    }

    function extensionOf(fileName) {
        const index = fileName.lastIndexOf(".");
        return index < 0 ? "" : fileName.slice(index).toLowerCase();
    }

    function formatBytes(bytes) {
        if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
        return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    }

    function clearSelectedFile() {
        state.file = null;
        elements.fileInput.value = "";
        elements.uploadButton.disabled = true;
        elements.filePrompt.textContent = "Drop a recording here";
        elements.fileDetails.replaceChildren(document.createTextNode("or "));
        elements.fileDetails.append(elements.browseButton);

        if (state.mediaUrl) URL.revokeObjectURL(state.mediaUrl);
        state.mediaUrl = null;
        state.mediaTranscriptId = null;

        if (state.transcript) {
            updateMediaForTranscript(state.transcript);
            renderSegments(state.transcript);
        } else {
            state.activeMediaTranscriptId = null;
            elements.video.pause();
            elements.audio.pause();
            elements.video.removeAttribute("src");
            elements.audio.removeAttribute("src");
            elements.video.hidden = true;
            elements.audio.hidden = true;
            elements.mediaHint.textContent = "Choose a recording above to preview it while reviewing segments.";
        }
    }

    function setSelectedFile(file) {
        if (!file) return;
        hideNotice();

        const extension = extensionOf(file.name);
        if (!acceptedExtensions.has(extension)) {
            clearSelectedFile();
            showNotice(
                `"${file.name}" is not supported. Choose an MP4, MOV, M4A, MP3, or WAV recording.`,
                "error");
            return;
        }
        if (file.size === 0) {
            clearSelectedFile();
            showNotice("This file is empty. Choose another recording.", "error");
            return;
        }
        if (file.size > maxFileSizeBytes) {
            clearSelectedFile();
            showNotice("This file exceeds the 150 MB upload limit.", "error");
            return;
        }

        state.file = file;
        elements.filePrompt.textContent = file.name;
        elements.fileDetails.textContent = `${formatBytes(file.size)} · Ready to upload`;
        elements.uploadButton.disabled = false;
        showMediaPreview(file);
    }

    function showMediaPreview(file) {
        if (state.mediaUrl) URL.revokeObjectURL(state.mediaUrl);
        state.mediaUrl = URL.createObjectURL(file);
        state.mediaTranscriptId = null;
        state.activeMediaTranscriptId = null;
        const isVideo = [".mp4", ".mov"].includes(extensionOf(file.name));

        elements.video.pause();
        elements.audio.pause();
        elements.video.removeAttribute("src");
        elements.audio.removeAttribute("src");
        elements.video.hidden = true;
        elements.audio.hidden = true;

        const player = isVideo ? elements.video : elements.audio;
        player.src = state.mediaUrl;
        player.hidden = false;
        elements.mediaHint.textContent = "Local preview. Playback seeking is available after this file is uploaded.";
        if (state.transcript) renderSegments(state.transcript);
    }

    function parseError(response, body) {
        return body?.title || body?.detail || body?.message || `Request failed (${response.status}).`;
    }

    async function requestJson(url, options = {}) {
        const response = await fetch(url, options);
        const body = await response.json().catch(() => null);
        if (!response.ok) throw new Error(parseError(response, body));
        return body;
    }

    function formatTime(seconds) {
        if (!Number.isFinite(seconds) || seconds < 0) return "--:--.---";
        const totalMs = Math.round(seconds * 1000);
        const hours = Math.floor(totalMs / 3600000);
        const minutes = Math.floor((totalMs % 3600000) / 60000);
        const secs = Math.floor((totalMs % 60000) / 1000);
        const ms = totalMs % 1000;
        return `${String(hours).padStart(2, "0")}:${String(minutes).padStart(2, "0")}:${String(secs).padStart(2, "0")}.${String(ms).padStart(3, "0")}`;
    }

    function setStatus(status) {
        const normalized = (status || "Uploaded").toLowerCase();
        elements.status.textContent = status || "Uploaded";
        elements.status.className = `status-badge ${normalized}`;
        const active = normalized === "uploaded" || normalized === "processing";
        elements.processingMessage.hidden = !active;
        elements.exportButton.hidden = normalized !== "completed";

        if (normalized === "uploaded") {
            elements.processingTitle.textContent = "Queued for processing";
            elements.processingDetail.textContent = "The background worker will start when the local AI processor is ready.";
        } else if (normalized === "processing") {
            elements.processingTitle.textContent = "Transcription in progress";
            elements.processingDetail.textContent = "Audio is being transcribed, aligned, and analyzed for speaker changes.";
        } else if (normalized === "failed") {
            elements.processingTitle.textContent = "Processing could not be completed";
            elements.processingDetail.textContent = "Check that the Python processor and model access are configured, then upload the recording again.";
        }
    }

    function recentTranscripts() {
        try {
            const value = JSON.parse(localStorage.getItem(recentStorageKey) || "[]");
            return Array.isArray(value) ? value : [];
        } catch {
            return [];
        }
    }

    function saveRecent(transcript) {
        const recent = recentTranscripts().filter(item => item.id !== transcript.id);
        recent.unshift({
            id: transcript.id,
            title: transcript.title || transcript.fileName || `Transcript ${transcript.id}`
        });
        localStorage.setItem(recentStorageKey, JSON.stringify(recent.slice(0, 8)));
        renderRecent();
    }

    function renderRecent() {
        const recent = recentTranscripts();
        elements.recentList.replaceChildren();
        if (!recent.length) {
            const empty = document.createElement("p");
            empty.className = "muted small";
            empty.textContent = "Your recent uploads will appear here.";
            elements.recentList.append(empty);
            return;
        }

        for (const item of recent) {
            const button = document.createElement("button");
            button.type = "button";
            button.className = "recent-item";
            button.textContent = `#${item.id} · ${item.title}`;
            button.title = `Open transcript ${item.id}`;
            button.addEventListener("click", () => loadTranscript(item.id));
            elements.recentList.append(button);
        }
    }

    async function uploadFile() {
        if (!state.file) return;
        hideNotice();
        elements.uploadButton.disabled = true;
        elements.progress.hidden = false;
        elements.progressMessage.textContent = "Uploading recording…";
        elements.progressValue.textContent = "0%";
        elements.progressBar.style.width = "0%";

        const formData = new FormData();
        formData.append("file", state.file);
        const xhr = new XMLHttpRequest();
        xhr.open("POST", "/api/media/upload");

        xhr.upload.addEventListener("progress", event => {
            if (!event.lengthComputable) return;
            const percent = Math.round((event.loaded / event.total) * 100);
            elements.progressValue.textContent = `${percent}%`;
            elements.progressBar.style.width = `${percent}%`;
        });

        xhr.addEventListener("load", async () => {
            let body = null;
            try { body = JSON.parse(xhr.responseText); } catch { /* Handled as a generic HTTP error below. */ }
            if (xhr.status < 200 || xhr.status >= 300) {
                showNotice(body?.title || body?.detail || body?.message || `Upload failed (${xhr.status}).`, "error");
                elements.uploadButton.disabled = false;
                elements.progress.hidden = true;
                return;
            }

            elements.progressMessage.textContent = "Upload complete · starting transcription";
            elements.progressValue.textContent = "100%";
            elements.progressBar.style.width = "100%";
            state.mediaTranscriptId = body.transcriptId;
            showNotice(`Recording uploaded. Transcript #${body.transcriptId} is ${body.status.toLowerCase()}.`, "success");
            try {
                await loadTranscript(body.transcriptId);
            } catch (error) {
                showNotice(`Upload succeeded, but the transcript could not be loaded: ${error.message}`, "error");
            } finally {
                elements.uploadButton.disabled = false;
            }
        });

        xhr.addEventListener("error", () => {
            showNotice("Could not reach the API. Confirm the application is running and try again.", "error");
            elements.uploadButton.disabled = false;
            elements.progress.hidden = true;
        });

        xhr.send(formData);
    }

    function updateMediaForTranscript(transcript) {
        const hasMatchingLocalMedia = state.mediaUrl
            && state.mediaTranscriptId === transcript.id;
        const isVideo = [".mp4", ".mov"].includes(extensionOf(transcript.fileName || ""));
        const player = isVideo ? elements.video : elements.audio;
        const inactivePlayer = isVideo ? elements.audio : elements.video;
        const source = hasMatchingLocalMedia
            ? state.mediaUrl
            : `/api/media/transcripts/${transcript.id}/file`;

        if (player.getAttribute("src") !== source) {
            player.pause();
            player.src = source;
            player.load();
        }

        inactivePlayer.pause();
        inactivePlayer.removeAttribute("src");
        inactivePlayer.load();
        inactivePlayer.hidden = true;
        inactivePlayer.controls = false;
        player.controls = true;
        player.hidden = false;
        state.activeMediaTranscriptId = transcript.id;
        elements.mediaHint.textContent = hasMatchingLocalMedia
            ? "Select a timestamp to jump to that moment in the recording."
            : "Playing the uploaded recording. Select a timestamp to jump to that moment.";
    }

    async function loadTranscript(transcriptId) {
        const id = Number(transcriptId);
        if (!Number.isInteger(id) || id < 1) {
            showNotice("Enter a valid transcript ID.", "error");
            return;
        }

        clearTimeout(state.pollTimer);
        try {
            const transcript = await requestJson(`/api/transcripts/${id}`);
            state.transcript = transcript;
            elements.workspace.hidden = false;
            elements.title.textContent = transcript.title || `Transcript ${transcript.id}`;
            elements.fileName.textContent = `${transcript.fileName || "Recording"} · Transcript #${transcript.id}`;
            elements.transcriptId.value = transcript.id;
            elements.exportButton.href = `/api/transcripts/${transcript.id}/export.docx`;
            setStatus(transcript.status);
            updateMediaForTranscript(transcript);
            renderSpeakers(transcript);
            renderSegments(transcript);
            saveRecent(transcript);
            elements.workspace.scrollIntoView({ behavior: "smooth", block: "start" });

            const status = (transcript.status || "").toLowerCase();
            if (status === "uploaded" || status === "processing") {
                state.pollTimer = setTimeout(() => pollTranscript(transcript.id), 2500);
            }
        } catch (error) {
            showNotice(`Could not load transcript: ${error.message}`, "error");
        }
    }

    async function pollTranscript(id) {
        try {
            const transcript = await requestJson(`/api/transcripts/${id}`);
            state.transcript = transcript;
            setStatus(transcript.status);
            renderSpeakers(transcript);
            renderSegments(transcript);
            saveRecent(transcript);
            const status = (transcript.status || "").toLowerCase();
            if (status === "uploaded" || status === "processing") {
                state.pollTimer = setTimeout(() => pollTranscript(id), 2500);
            } else if (status === "completed") {
                showNotice("Transcription is ready. Review speakers and export the DOCX when you’re done.", "success");
            } else if (status === "failed") {
                showNotice("Transcription failed. Check the API and processor logs before retrying.", "error");
            }
        } catch (error) {
            elements.processingDetail.textContent = `Could not refresh status: ${error.message}. Retrying shortly…`;
            state.pollTimer = setTimeout(() => pollTranscript(id), 5000);
        }
    }

    function renderSpeakers(transcript) {
        const speakers = transcript.speakers || [];
        elements.speakerCount.textContent = speakers.length;
        elements.speakerList.replaceChildren();

        if (!speakers.length) {
            const empty = document.createElement("p");
            empty.className = "muted small empty-speakers";
            empty.textContent = transcript.status === "Completed"
                ? "No speakers were detected in this recording."
                : "Speaker labels appear when processing completes.";
            elements.speakerList.append(empty);
            return;
        }

        for (const speaker of speakers) {
            const card = document.createElement("div");
            card.className = "speaker-card";
            const top = document.createElement("div");
            top.className = "speaker-card-top";
            const avatar = document.createElement("span");
            avatar.className = "speaker-avatar";
            avatar.textContent = speaker.speakerLabel.replace("Speaker ", "S");
            const label = document.createElement("span");
            label.className = "speaker-label";
            label.textContent = speaker.speakerLabel;
            top.append(avatar, label);

            if (speaker.isConfirmed && speaker.displayName) {
                const confirmed = document.createElement("span");
                confirmed.className = "confirmed-tag";
                confirmed.textContent = "Confirmed";
                top.append(confirmed);
            }

            const form = document.createElement("form");
            form.className = "speaker-form";
            const input = document.createElement("input");
            input.type = "text";
            input.maxLength = 200;
            input.placeholder = "Assign a real name";
            input.setAttribute("aria-label", `Display name for ${speaker.speakerLabel}`);
            input.value = speaker.displayName || "";
            const save = document.createElement("button");
            save.type = "submit";
            save.textContent = "Save";
            form.append(input, save);
            form.addEventListener("submit", async event => {
                event.preventDefault();
                save.disabled = true;
                try {
                    await requestJson(
                        `/api/transcripts/${transcript.id}/speakers/${speaker.id}`,
                        {
                            method: "PUT",
                            headers: { "Content-Type": "application/json" },
                            body: JSON.stringify({ displayName: input.value.trim() || null })
                        }
                    );
                    await loadTranscript(transcript.id);
                    showNotice(`${speaker.speakerLabel} name saved.`, "success");
                } catch (error) {
                    showNotice(`Could not save speaker name: ${error.message}`, "error");
                    save.disabled = false;
                }
            });
            card.append(top, form);
            elements.speakerList.append(card);
        }
    }

    function renderSegments(transcript) {
        const query = elements.search.value.trim().toLowerCase();
        const allSegments = transcript.segments || [];
        const segments = allSegments.filter(segment => {
            const speaker = segment.speakerDisplayName || segment.speakerLabel || "";
            return !query || `${segment.displayText} ${speaker}`.toLowerCase().includes(query);
        });
        elements.segments.replaceChildren();

        if (!segments.length) {
            const empty = document.createElement("div");
            empty.className = "empty-state";
            const heading = document.createElement("strong");
            heading.textContent = allSegments.length ? "No matching segments" : "Waiting for the transcript";
            const detail = document.createElement("p");
            detail.textContent = allSegments.length
                ? "Try another search phrase."
                : "Once processing is complete, timestamped segments will appear here.";
            empty.append(heading, detail);
            elements.segments.append(empty);
            elements.segmentCount.textContent = "";
            return;
        }

        for (const segment of segments) {
            const row = document.createElement("article");
            row.className = "segment-row";
            const time = document.createElement("button");
            time.type = "button";
            time.className = "segment-time";
            time.textContent = formatTime(segment.startTime);
            time.disabled = state.activeMediaTranscriptId !== transcript.id;
            time.title = time.disabled ? "Load this transcript recording to seek" : "Play from this timestamp";
            time.addEventListener("click", () => seekTo(segment.startTime, transcript.id));

            const content = document.createElement("div");
            if (segment.speakerLabel || segment.speakerDisplayName) {
                const speaker = document.createElement("span");
                speaker.className = "segment-speaker";
                speaker.textContent = segment.speakerDisplayName || segment.speakerLabel;
                content.append(speaker);
            }
            const text = document.createElement("p");
            text.className = "segment-text";
            text.textContent = segment.displayText || segment.originalText || "";
            const edit = document.createElement("button");
            edit.type = "button";
            edit.className = "segment-edit-button";
            edit.textContent = segment.correctedText ? "Edit correction" : "Correct text";
            edit.addEventListener("click", () => openCorrectionEditor(content, segment, transcript.id));
            content.append(text, edit);
            row.append(time, content);
            elements.segments.append(row);
        }

        elements.segmentCount.textContent = query
            ? `${segments.length} of ${allSegments.length} segments`
            : `${allSegments.length} segments`;
    }

    function seekTo(seconds, transcriptId) {
        if (state.activeMediaTranscriptId !== transcriptId || !Number.isFinite(seconds)) return;
        const player = elements.video.hidden ? elements.audio : elements.video;
        player.currentTime = seconds;
        player.play().catch(() => {});
    }

    function openCorrectionEditor(container, segment, transcriptId) {
        const editor = document.createElement("div");
        editor.className = "correction-editor";
        const textarea = document.createElement("textarea");
        textarea.setAttribute("aria-label", `Correct transcript segment ${segment.sequenceNumber}`);
        textarea.value = segment.correctedText ?? segment.originalText ?? "";
        const actions = document.createElement("div");
        actions.className = "editor-actions";
        const save = document.createElement("button");
        save.type = "button";
        save.textContent = "Save correction";
        const cancel = document.createElement("button");
        cancel.type = "button";
        cancel.className = "cancel";
        cancel.textContent = "Cancel";
        cancel.addEventListener("click", () => renderSegments(state.transcript));
        save.addEventListener("click", async () => {
            save.disabled = true;
            cancel.disabled = true;
            try {
                await requestJson(
                    `/api/transcripts/${transcriptId}/segments/${segment.id}/correction`,
                    {
                        method: "PUT",
                        headers: { "Content-Type": "application/json" },
                        body: JSON.stringify({ correctedText: textarea.value.trim() || null })
                    }
                );
                await loadTranscript(transcriptId);
                showNotice("Transcript correction saved. The original recognition text is preserved.", "success");
            } catch (error) {
                showNotice(`Could not save correction: ${error.message}`, "error");
                save.disabled = false;
                cancel.disabled = false;
            }
        });
        actions.append(save, cancel);
        editor.append(textarea, actions);
        container.replaceChildren(editor);
        textarea.focus();
    }

    elements.browseButton.addEventListener("click", event => {
        event.stopPropagation();
        elements.fileInput.click();
    });
    elements.dropZone.addEventListener("click", event => {
        if (event.target !== elements.browseButton) elements.fileInput.click();
    });
    elements.dropZone.addEventListener("keydown", event => {
        if (event.key === "Enter" || event.key === " ") {
            event.preventDefault();
            elements.fileInput.click();
        }
    });
    elements.fileInput.addEventListener("change", () => setSelectedFile(elements.fileInput.files[0]));
    elements.uploadButton.addEventListener("click", uploadFile);
    elements.lookupForm.addEventListener("submit", event => {
        event.preventDefault();
        loadTranscript(elements.transcriptId.value);
    });
    elements.search.addEventListener("input", () => {
        if (state.transcript) renderSegments(state.transcript);
    });

    for (const eventName of ["dragenter", "dragover"]) {
        elements.dropZone.addEventListener(eventName, event => {
            event.preventDefault();
            elements.dropZone.classList.add("is-dragging");
        });
    }
    for (const eventName of ["dragleave", "drop"]) {
        elements.dropZone.addEventListener(eventName, event => {
            event.preventDefault();
            elements.dropZone.classList.remove("is-dragging");
        });
    }
    elements.dropZone.addEventListener("drop", event => {
        const file = event.dataTransfer?.files?.[0];
        if (file) setSelectedFile(file);
    });

    renderRecent();
})();
