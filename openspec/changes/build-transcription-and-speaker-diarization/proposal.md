# Build transcription and speaker diarization

## Why

Uploads currently create a `Transcript` and a pending `ProcessingJob`, but the project has no processing worker or AI integration. Meeting recordings need to be converted into timestamped transcript segments and anonymous speaker identities, with a way for users to assign real names afterward.

## What Changes

- Add asynchronous processing of previously uploaded audio and video using FFmpeg, Whisper/WhisperX, and pyannote.audio.
- Add a separate local AI-processing component and a versioned interface between it and ASP.NET Core.
- Add a .NET background worker that claims pending transcription jobs, updates job state, validates results, and persists transcript segments and speakers through EF Core.
- Add transcript-reading and speaker-name assignment APIs that expose user-assigned names across associated segments.
- Preserve recognized text in `TranscriptSegment.OriginalText`; leave `CorrectedText` available for later user edits.

## Capabilities

### New Capabilities
- `transcription-processing`: Process uploaded recordings asynchronously and persist timestamped transcript output and job status.
- `speaker-management`: Persist diarized speakers and segment associations, and let users assign real names.

### Modified Capabilities
- None. This change consumes the existing upload-created `ProcessingJob` and media records.

## Impact

- Adds an ASP.NET Core background processing coordinator and APIs in the existing `Smartsystem.*` namespaces.
- Adds a separate local Python processing component that orchestrates FFmpeg, WhisperX/Whisper alignment, and pyannote.audio; the Python component does not connect directly to SQL Server.
- Reuses `Transcript`, `MediaFile`, `ProcessingJob`, `Speaker`, and `TranscriptSegment`; schema changes and migrations must be confirmed against the target database before implementation.
- Does not run AI processing in the upload request and does not infer a person's real-world identity from a diarization result.

## Out of Scope

- Automatically determining speakers' real-world names.
- Editing transcript text or populating `CorrectedText` during recognition.
- Word export, a web user interface, cloud processing, or a distributed external queue.

## Decisions Needed Before Implementation

- Confirm supported languages, model versions, diarization model/license, and CPU/GPU deployment expectations.
- Confirm the local processor transport and deployment boundary. The design recommends a loopback-only, versioned HTTP interface with a shared read-only media directory.
- Define retry/recovery policy for jobs left in `Processing` after a process or machine failure.
- Confirm authentication/authorization policy for assigning speaker names; the inspected API currently has no authentication setup.
