# Build media upload API

## Why

The project already has `Transcript`, `MediaFile`, and `ProcessingJob` EF Core models, but no upload endpoint or upload workflow. A single upload API will safely persist supported media files and create the transcript and pending processing job records required by later transcription work.

## What Changes

- Add an HTTP API for uploading MP4, MOV, MP3, and WAV files.
- Validate the extension and configured maximum file size before storing a file.
- Save uploads under the application-level `Uploads` directory using a server-generated name.
- Persist media metadata, a new transcript, and a pending transcription job through EF Core.
- Return the newly created transcript and processing job IDs.
- Record speaker diarization as a future transcription-stage requirement: detect multiple voices, assign labels such as `Speaker 1`, allow users to assign real names that display across all segments for that speaker, and preserve speaker timestamps and associations in Word exports.
- Keep that speaker functionality out of this change; the existing speaker-related models remain available for later processing work.

## Capabilities

### New Capabilities
- `media-upload`: Upload and validate media, save it locally, persist related records, and return their identifiers.

### Modified Capabilities
- None.

## Impact

- Adds an API controller, request/response DTOs, and an upload service following the existing `Smartsystem.*` namespaces.
- Uses the existing `AppDbContext`, `Transcript`, `MediaFile`, and `ProcessingJob` types.
- Requires the SQL Server schema to contain the corresponding tables; the repository currently has no checked-in migrations.
- Adds configurable upload-size policy. The maximum size must be decided before implementation; it is not specified in the request.
- No speaker diarization, transcript segments, real-name assignment, or Word export behavior is implemented by this change.
