
import os
import subprocess
import tempfile
import logging

from pathlib import Path
from typing import Any

from whisperx.diarize import DiarizationPipeline

from .core import normalize_result
from .settings import ProcessorConfigurationError, Settings


logger = logging.getLogger(__name__)


class WhisperXPipeline:

    def __init__(self, settings: Settings) -> None:

        try:
            import torch
            import whisperx

        except ImportError as exception:
            raise ProcessorConfigurationError(
                "Install the processor requirements in the supported Python environment."
            ) from exception

        self._settings = settings
        self._torch = torch
        self._whisperx = whisperx

        # -------------------------------------------------
        # 1. Configure FFmpeg
        # -------------------------------------------------

        ffmpeg_executable = Path(settings.ffmpeg_path)

        if ffmpeg_executable.is_file():

            ffmpeg_directory = str(ffmpeg_executable.parent)

            # Make FFmpeg accessible to WhisperX and subprocesses.
            os.environ["PATH"] = (
                ffmpeg_directory
                + os.pathsep
                + os.environ.get("PATH", "")
            )

            self._ffmpeg_path = str(ffmpeg_executable.resolve())

        else:
            raise ProcessorConfigurationError(
                f"FFmpeg executable was not found: {settings.ffmpeg_path}"
            )

        try:
            subprocess.run(
                [self._ffmpeg_path, "-version"],
                check=True,
                capture_output=True,
                text=True,
                timeout=30,
            )

        except (OSError, subprocess.SubprocessError) as exception:
            raise ProcessorConfigurationError(
                "FFmpeg exists but could not be executed. "
                "Check its installation and dependencies."
            ) from exception

        logger.info("FFmpeg configured successfully: %s", self._ffmpeg_path)

        # -------------------------------------------------
        # 2. Configure processing device
        # -------------------------------------------------

        if settings.device == "auto":

            self._device = (
                "cuda" if torch.cuda.is_available() else "cpu"
            )

        elif settings.device == "cuda" and not torch.cuda.is_available():

            raise ProcessorConfigurationError(
                "DEVICE=cuda was requested but CUDA is unavailable."
            )

        elif settings.device in {"cpu", "cuda"}:

            self._device = settings.device

        else:

            raise ProcessorConfigurationError(
                "DEVICE must be auto, cpu, or cuda."
            )

        # -------------------------------------------------
        # 3. Configure compute type
        # -------------------------------------------------

        if settings.compute_type == "auto":

            self._compute_type = (
                "float16" if self._device == "cuda" else "int8"
            )

        else:

            self._compute_type = settings.compute_type

        # -------------------------------------------------
        # 4. Load WhisperX model
        # -------------------------------------------------

        logger.info(
            "Loading WhisperX model: %s",
            settings.whisper_model,
        )

        self._whisper_model = whisperx.load_model(
            settings.whisper_model,
            self._device,
            compute_type=self._compute_type,
        )

        # -------------------------------------------------
        # 5. Load Pyannote diarization model
        # -------------------------------------------------

        logger.info(
            "Loading pyannote model: %s",
            settings.pyannote_model,
        )

        self._diarization_model = DiarizationPipeline(
            model_name=settings.pyannote_model,
            token=settings.hf_token,
            device=self._device,
        )

        # Cache alignment models by language.
        self._align_models: dict[str, tuple[Any, Any]] = {}

        logger.info(
            "Loaded WhisperX model %s and pyannote model %s "
            "on %s (%s).",
            settings.whisper_model,
            settings.pyannote_model,
            self._device,
            self._compute_type,
        )

    # -----------------------------------------------------
    # 6. Main transcription pipeline
    # -----------------------------------------------------

    def process(
        self,
        media_path: Path,
    ) -> dict[str, list[dict[str, Any]]]:

        if not media_path.is_file():
            raise FileNotFoundError(
                f"Uploaded media does not exist: {media_path}"
            )

        logger.info("Starting transcription for: %s", media_path.name)

        with tempfile.TemporaryDirectory(
            prefix="smartsystem-audio-"
        ) as work_directory:

            audio_path = (
                Path(work_directory) / "normalized-audio.wav"
            )

            # Extract and normalize audio using FFmpeg.
            self._extract_audio(media_path, audio_path)

            logger.info("Audio extraction completed successfully.")

            # Load normalized audio into memory.
            audio = self._whisperx.load_audio(str(audio_path))

            logger.info("Audio loaded. Starting transcription.")

            # -------------------------------------------------
            # 7. Transcription
            # -------------------------------------------------

            transcription = self._whisper_model.transcribe(
                audio,
                batch_size=self._settings.batch_size,
                language=self._settings.language,
            )

            raw_segments = transcription.get("segments", [])

            if not raw_segments:
                logger.warning("No speech segments were detected.")
                return normalize_result([])

            language = transcription.get("language")

            if not language:
                raise RuntimeError(
                    "WhisperX did not return a transcription language."
                )

            logger.info(
                "Transcription completed. Detected language: %s",
                language,
            )

            # -------------------------------------------------
            # 8. Word-level alignment
            # -------------------------------------------------

            if language not in self._align_models:

                logger.info(
                    "Loading alignment model for language: %s",
                    language,
                )

                self._align_models[language] = (
                    self._whisperx.load_align_model(
                        language_code=language,
                        device=self._device,
                    )
                )

            align_model, align_metadata = self._align_models[language]

            aligned = self._whisperx.align(
                raw_segments,
                align_model,
                align_metadata,
                audio,
                self._device,
                return_char_alignments=False,
            )

            logger.info("Word-level alignment completed.")

            # -------------------------------------------------
            # 9. Speaker diarization
            # -------------------------------------------------

            # Pass the NumPy waveform directly.
            # WhisperX handles the tensor conversion internally.
            diarization = self._diarization_model(
                audio,
                min_speakers=self._settings.min_speakers,
                max_speakers=self._settings.max_speakers,
            )

            logger.info("Speaker diarization completed.")

            # -------------------------------------------------
            # 10. Assign speakers to transcript segments
            # -------------------------------------------------

            combined = self._whisperx.assign_word_speakers(
                diarization,
                aligned,
            )

            final_segments = combined.get("segments", [])

            result = normalize_result(final_segments)

            logger.info(
                "Processing completed. Total segments: %s",
                len(result.get("segments", [])),
            )

            return result

    # -----------------------------------------------------
    # 11. Extract and normalize audio using FFmpeg
    # -----------------------------------------------------

    def _extract_audio(
        self,
        media_path: Path,
        output_path: Path,
    ) -> None:

        command = [
            self._ffmpeg_path,
            "-nostdin",
            "-hide_banner",
            "-loglevel",
            "error",
            "-y",
            "-i",
            str(media_path),
            "-vn",
            "-ac",
            "1",
            "-ar",
            "16000",
            "-c:a",
            "pcm_s16le",
            str(output_path),
        ]

        try:

            subprocess.run(
                command,
                check=True,
                capture_output=True,
                text=True,
                timeout=self._settings.ffmpeg_timeout_seconds,
            )

        except FileNotFoundError as exception:

            raise ProcessorConfigurationError(
                "FFmpeg executable could not be launched. "
                "Check FFMPEG_PATH."
            ) from exception

        except subprocess.TimeoutExpired as exception:

            raise RuntimeError(
                "FFmpeg exceeded FFMPEG_TIMEOUT_SECONDS."
            ) from exception

        except subprocess.CalledProcessError as exception:

            error_message = (
                exception.stderr.strip()
                if exception.stderr
                else "Unknown FFmpeg error."
            )

            logger.error(
                "FFmpeg failed with exit code %s: %s",
                exception.returncode,
                error_message,
            )

            raise RuntimeError(
                f"FFmpeg could not extract audio: {error_message}"
            ) from exception

        if not output_path.is_file() or output_path.stat().st_size == 0:

            raise RuntimeError(
                "FFmpeg did not produce a valid normalized audio file."
            )
