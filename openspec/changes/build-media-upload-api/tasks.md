# Tasks: Build media upload API

- [ ] 1. Confirm the numeric maximum upload size and request contract with the product owner.
- [ ] 2. Inspect the target SQL Server schema and agree whether/how EF Core migrations are managed; ensure the transcript, media, and processing-job tables are available.
- [ ] 3. Add validated upload options bound to `UploadSettings:MaxFileSizeMB` in `appsettings.json`; enforce it as the file-size limit and derive request limits with room for multipart framing overhead.
- [ ] 4. Add request and response DTOs in the existing `Smartsystem.*` namespace convention; accept exactly one multipart field named `file` and define the JSON fields `message`, `transcriptId`, `processingJobId`, and `status`.
- [ ] 5. Implement a media upload service that validates extension, non-empty content, configured size, and media signatures/content where practical; writes under the application-root `Uploads` folder with a unique server-generated filename; and never uses the submitted filename as a storage path.
- [ ] 6. Make file and database persistence failure-safe: use one database transaction for related records, roll it back on failure, and remove temporary/final request files where possible while surfacing cleanup failures.
- [ ] 7. Implement `POST /api/media/upload` to reject requests that do not contain exactly one file, create the transcript/media/job records, and return HTTP 201 Created with the defined JSON response and `status` of `Pending`.
- [ ] 8. Add focused tests for supported extensions (including casing), unsupported/empty/mismatched content, zero/multiple files, configured size boundaries, exact successful response shape/status, and storage/database failure cleanup.
- [ ] 9. Verify the API contract with the project's OpenAPI output and build/test the project.

Speaker diarization, speaker naming, transcript-segment generation, and Word-export changes are explicitly outside this change and must not be implemented as part of these tasks.
