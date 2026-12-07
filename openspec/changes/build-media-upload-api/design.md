# Design: Build media upload API

## Context

The application targets .NET 10, registers controllers and SQL Server EF Core in `Program.cs`, and uses `Smartsystem.Data` and `Smartsystem.Models`. `AppDbContext` already exposes `Transcripts`, `MediaFiles`, and `ProcessingJobs`. The corresponding models contain the fields needed for an initial upload workflow. There are no existing controller, DTO, service, or EF migration source files in the project to extend.

The project has an application-root `Uploads` directory. Uploads should remain outside `wwwroot` so they are not served as public static files.

## Goals and non-goals

### Goals

- Accept exactly one media file per multipart request, in the `file` field, for MP4, MOV, MP3, or WAV.
- Reject invalid extensions, mismatched inspectable media content, and files larger than the configured limit before permanent storage.
- Persist the file and related database records with clear cleanup behavior for failures.
- Return HTTP 201 Created with a JSON response containing `message`, `transcriptId`, `processingJobId`, and `status`.

### Non-goals

- Starting transcription or identifying speakers during upload.
- Implementing a diarization provider, speaker-name API, transcript-segment API, or Word export changes.
- Extracting media duration during upload; `MediaFile.DurationSeconds` may remain null.
- Introducing cloud/object storage, authentication, or a background queue implementation.

## Proposed flow

1. `POST /api/media/upload` accepts a multipart form request containing exactly one `IFormFile` in the `file` field. Reject requests with zero or multiple files.
2. The controller delegates to an upload service. The service validates that the file is non-empty, its extension is in the case-insensitive allow-list (`.mp4`, `.mov`, `.mp3`, `.wav`), and its length does not exceed the configured maximum.
3. Inspect the content signature/container where practical for the supported formats, reject recognizable extension/content mismatches, and do not rely on the submitted MIME type or extension alone as proof of media content.
4. Generate a unique server-side storage name; never use the submitted filename as a storage path. Preserve the submitted filename only as metadata, with safe display handling.
5. Write the upload beneath `Uploads` resolved from the application's content root, not from the process working directory and not beneath `wwwroot`.
6. Create a `Transcript` (title derived from the submitted filename without its extension; status `Uploaded`), a `MediaFile` (original filename, generated relative storage path, normalized extension/type, byte size, upload timestamp), and a `ProcessingJob` (type `Transcription`, status `Pending`) using the same scoped `AppDbContext`.
7. Save the records and return HTTP 201 Created with this JSON shape:

   ```json
   {
     "message": "Media uploaded successfully",
     "transcriptId": 123,
     "processingJobId": 456,
     "status": "Pending"
   }
   ```

The controller should return a client error for a missing/multiple, empty, unsupported, content-mismatched, or oversized upload and a server error for unexpected storage or database failures. Errors must not be reported as successful uploads.

## Consistency and failure handling

The filesystem and SQL Server do not share a transaction. The implementation should write to a uniquely named temporary file under the upload directory, begin one EF Core transaction for the transcript/media/job records, and promote the file to its unique final name before committing the database transaction. If validation, file I/O, database persistence, or transaction commit fails, roll back database changes and remove any temporary or final file created by that request where possible. Surface/log cleanup failures rather than silently ignoring them, and do not return a success-shaped response. The implementation should document and test the ordering/compensation behavior, including the unavoidable process-crash window.

## Configuration and limits

Read `UploadSettings:MaxFileSizeMB` from `appsettings.json`, bind and validate it at startup, and use it as the maximum file payload size in service validation. Derive multipart/request-body limits from the same configured value while accounting for multipart framing overhead, so a valid file at the configured maximum can be submitted. The maximum numeric value is unresolved and must be approved before implementation. Convert megabytes consistently to bytes and reject invalid or non-positive configuration rather than silently applying a default.

## Persistence

Use the existing model types and `Smartsystem.Models` namespace; do not add speaker or segment rows during upload. Confirm the target database contains tables matching the current EF model. There are no checked-in migrations, so determine the database's current schema and migration ownership before generating or applying a migration.

## Speaker diarization compatibility (future)

Speaker detection belongs in the later transcription-processing stage, after upload has created a pending job. This upload API must not perform diarization or create placeholder speakers/segments. Keep the existing `Speaker` (`TranscriptId`, `SpeakerLabel`, `DisplayName`, `IsConfirmed`) and `TranscriptSegment` (`SpeakerId`, `StartTime`, `EndTime`) model shape intact. Future processing should detect multiple voices, create speakers associated with the transcript, and assign labels such as `Speaker 1`, `Speaker 2`, and `Speaker 3`. Future speaker-management functionality should let users assign real names and display each assigned name across all transcript segments belonging to that speaker. Word exports should preserve segment timestamps and speaker associations/labels (including user-assigned names). These are future requirements only, not tasks in this change.

## Decisions and open questions

- **Maximum upload size:** The setting key is `UploadSettings:MaxFileSizeMB`; its numeric value is not given. Choose and document a product-approved value before implementation.
- **Database migration:** No migration files are present. Verify whether the deployed database already has the required tables and agree on migration ownership before changing schema.
- **Request contract:** Use one multipart field named `file`; confirm if clients need any additional transcript title or metadata fields before implementation.
- **Media inspection:** Use practical signature/container inspection for the supported formats; submitted MIME types are untrusted and must not be treated as validation.
