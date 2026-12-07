import tempfile
import unittest
from pathlib import Path

from processor.core import ProcessorInputError, normalize_result, resolve_media_path


class ResolveMediaPathTests(unittest.TestCase):
    def test_resolves_existing_file_beneath_media_root(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            uploads = root / "Uploads"
            uploads.mkdir()
            media = uploads / "recording.wav"
            media.write_bytes(b"RIFF")

            result = resolve_media_path(root, "Uploads/recording.wav")

            self.assertEqual(media.resolve(), result)

    def test_rejects_traversal_outside_media_root(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            outside = root.parent / f"{root.name}-outside.wav"
            outside.write_bytes(b"RIFF")
            self.addCleanup(outside.unlink, missing_ok=True)

            with self.assertRaises(ProcessorInputError):
                resolve_media_path(root, f"../{outside.name}")

    def test_rejects_missing_file(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            with self.assertRaises(ProcessorInputError):
                resolve_media_path(Path(temporary_directory), "Uploads/missing.wav")

    def test_rejects_file_outside_uploads_even_if_under_media_root(self) -> None:
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            (root / "settings.json").write_text("{}", encoding="utf-8")

            with self.assertRaises(ProcessorInputError):
                resolve_media_path(root, "settings.json")


class NormalizeResultTests(unittest.TestCase):
    def test_orders_segments_and_speakers_by_first_appearance(self) -> None:
        result = normalize_result(
            [
                {
                    "start": 4.0,
                    "end": 5.0,
                    "text": "Second speaker",
                    "speaker": "SPEAKER_B",
                },
                {
                    "start": 1.0,
                    "end": 2.0,
                    "text": "First speaker",
                    "speaker": "SPEAKER_A",
                },
            ]
        )

        self.assertEqual(
            ["First speaker", "Second speaker"],
            [segment["text"] for segment in result["segments"]],
        )
        self.assertEqual(
            ["SPEAKER_A", "SPEAKER_B"],
            [speaker["speakerKey"] for speaker in result["speakers"]],
        )

    def test_rejects_invalid_timestamps(self) -> None:
        with self.assertRaises(ProcessorInputError):
            normalize_result(
                [{"start": 3.0, "end": 1.0, "text": "Invalid", "speaker": None}]
            )


if __name__ == "__main__":
    unittest.main()
