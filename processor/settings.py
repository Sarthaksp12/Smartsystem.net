
from dotenv import load_dotenv
from pathlib import Path
from dataclasses import dataclass
import os


class ProcessorConfigurationError(RuntimeError):
    """Raised when processor configuration is invalid."""
    pass


@dataclass(frozen=True)
class Settings:
    media_root: Path
    ffmpeg_path: str
    ffmpeg_timeout_seconds: int
    hf_token: str
    whisper_model: str
    pyannote_model: str
    language: str | None
    device: str
    compute_type: str
    batch_size: int
    max_concurrent_jobs: int
    min_speakers: int | None
    max_speakers: int | None

    @classmethod
    def from_environment(cls) -> "Settings":

        # -------------------------------------------------
        # 1. Load environment variables
        # -------------------------------------------------

        processor_directory = Path(__file__).resolve().parent
        env_path = processor_directory / ".env"

        if not env_path.is_file():
            raise ProcessorConfigurationError(
                f"Processor .env file was not found: {env_path}"
            )

        load_dotenv(dotenv_path=env_path, override=False)

        # -------------------------------------------------
        # 2. Hugging Face token
        # -------------------------------------------------

        token = os.environ.get("HF_TOKEN", "").strip()

        if not token:
            raise ProcessorConfigurationError(
                "HF_TOKEN is missing. Configure your Hugging Face "
                "token in processor/.env."
            )

        # -------------------------------------------------
        # 3. Media root directory
        # -------------------------------------------------

        # settings.py is inside Smartsystem/processor/
        # parents[1] resolves to Smartsystem/
        default_media_root = Path(__file__).resolve().parents[1]

        media_root_value = os.environ.get(
            "PROCESSOR_MEDIA_ROOT",
            str(default_media_root)
        ).strip()

        media_root = Path(media_root_value).expanduser().resolve()

        if not media_root.exists():
            raise ProcessorConfigurationError(
                f"Media root directory does not exist: {media_root}"
            )

        if not media_root.is_dir():
            raise ProcessorConfigurationError(
                f"Media root is not a directory: {media_root}"
            )

        # -------------------------------------------------
        # 4. FFmpeg configuration
        # -------------------------------------------------

        ffmpeg_path = os.environ.get(
            "FFMPEG_PATH",
            "ffmpeg"
        ).strip().strip('"')

        if not ffmpeg_path:
            raise ProcessorConfigurationError(
                "FFMPEG_PATH cannot be empty."
            )

        # Resolve an explicitly supplied executable path.
        if (
            Path(ffmpeg_path).is_absolute()
            or "\\" in ffmpeg_path
            or "/" in ffmpeg_path
        ):
            ffmpeg_executable = Path(ffmpeg_path).expanduser().resolve()

            if not ffmpeg_executable.is_file():
                raise ProcessorConfigurationError(
                    f"FFmpeg executable was not found: "
                    f"{ffmpeg_executable}"
                )

            ffmpeg_path = str(ffmpeg_executable)

        # If just 'ffmpeg' was supplied, pipeline.py
        # will resolve it through the system PATH.

        # -------------------------------------------------
        # 5. Language configuration
        # -------------------------------------------------

        language_value = os.environ.get(
            "WHISPER_LANGUAGE",
            "auto"
        ).strip()

        language = (
            None
            if language_value.lower() in {"", "auto"}
            else language_value
        )

        # -------------------------------------------------
        # 6. Return processor settings
        # -------------------------------------------------

        return cls(
            media_root=media_root,

            ffmpeg_path=ffmpeg_path,

            ffmpeg_timeout_seconds=_positive_int(
                "FFMPEG_TIMEOUT_SECONDS",
                21600
            ),

            hf_token=token,

            whisper_model=os.environ.get(
                "WHISPER_MODEL",
                "small"
            ).strip(),

            pyannote_model=os.environ.get(
                "PYANNOTE_MODEL",
                "pyannote/speaker-diarization-community-1"
            ).strip(),

            language=language,

            device=os.environ.get(
                "DEVICE",
                "auto"
            ).strip().lower(),

            compute_type=os.environ.get(
                "COMPUTE_TYPE",
                "auto"
            ).strip().lower(),

            batch_size=_positive_int(
                "BATCH_SIZE",
                4
            ),

            max_concurrent_jobs=_positive_int(
                "MAX_CONCURRENT_JOBS",
                1
            ),

            min_speakers=_optional_positive_int(
                "MIN_SPEAKERS"
            ),

            max_speakers=_optional_positive_int(
                "MAX_SPEAKERS"
            ),
        )


# ---------------------------------------------------------
# 7. Validate positive integer environment variables
# ---------------------------------------------------------

def _positive_int(name: str, default: int) -> int:

    raw_value = os.environ.get(name)

    if raw_value is None:
        return default

    try:
        value = int(raw_value)

    except ValueError as exception:
        raise ProcessorConfigurationError(
            f"{name} must be a positive integer."
        ) from exception

    if value <= 0:
        raise ProcessorConfigurationError(
            f"{name} must be a positive integer."
        )

    return value


# ---------------------------------------------------------
# 8. Validate optional positive integer variables
# ---------------------------------------------------------

def _optional_positive_int(name: str) -> int | None:

    raw_value = os.environ.get(name, "").strip()

    if not raw_value:
        return None

    try:
        value = int(raw_value)

    except ValueError as exception:
        raise ProcessorConfigurationError(
            f"{name} must be a positive integer."
        ) from exception

    if value <= 0:
        raise ProcessorConfigurationError(
            f"{name} must be a positive integer."
        )

    return value
