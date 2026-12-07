import math
from pathlib import Path, PureWindowsPath
from typing import Any


class ProcessorInputError(ValueError):
    pass


def resolve_media_path(media_root: Path, media_key: str) -> Path:
    if not media_key or "\x00" in media_key:
        raise ProcessorInputError("A valid media key is required.")

    windows_key = PureWindowsPath(media_key)
    relative_key = Path(media_key.replace("\\", "/"))
    if windows_key.is_absolute() or windows_key.drive or relative_key.is_absolute():
        raise ProcessorInputError("The media key must be relative to the configured media root.")
    if not relative_key.parts or relative_key.parts[0].casefold() != "uploads":
        raise ProcessorInputError("The media key must identify a file beneath Uploads.")

    root = media_root.resolve(strict=True)
    try:
        media_path = (root / relative_key).resolve(strict=True)
        media_path.relative_to(root)
    except (OSError, ValueError) as exception:
        raise ProcessorInputError(
            "The media key does not resolve to a file beneath the configured media root."
        ) from exception

    if not media_path.is_file():
        raise ProcessorInputError("The media key does not identify a regular file.")
    return media_path


def normalize_result(raw_segments: list[dict[str, Any]]) -> dict[str, list[dict[str, Any]]]:
    normalized: list[dict[str, Any]] = []
    speaker_first_start: dict[str, float] = {}

    for index, segment in enumerate(raw_segments):
        try:
            start = float(segment["start"])
            end = float(segment["end"])
            text = segment["text"]
            speaker_key = segment.get("speaker")
        except (KeyError, TypeError, ValueError) as exception:
            raise ProcessorInputError("Recognition returned an incomplete segment.") from exception

        if (
            not math.isfinite(start)
            or not math.isfinite(end)
            or start < 0
            or end < start
            or not isinstance(text, str)
            or not text.strip()
        ):
            raise ProcessorInputError("Recognition returned invalid segment text or timestamps.")
        if speaker_key is not None and (
            not isinstance(speaker_key, str) or not speaker_key.strip()
        ):
            raise ProcessorInputError("Diarization returned an invalid speaker key.")

        normalized.append(
            {
                "startSeconds": start,
                "endSeconds": end,
                "text": text,
                "speakerKey": speaker_key,
                "_index": index,
            }
        )
        if speaker_key is not None:
            speaker_first_start[speaker_key] = min(
                start,
                speaker_first_start.get(speaker_key, start),
            )

    normalized.sort(key=lambda segment: (segment["startSeconds"], segment["_index"]))
    for segment in normalized:
        del segment["_index"]

    speaker_keys = sorted(
        speaker_first_start,
        key=lambda key: (speaker_first_start[key], key),
    )
    return {
        "segments": normalized,
        "speakers": [{"speakerKey": key} for key in speaker_keys],
    }
