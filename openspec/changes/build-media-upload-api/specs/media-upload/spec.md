# Media upload

## ADDED Requirements

### Requirement: Accept supported media uploads
The system SHALL provide an HTTP endpoint that accepts exactly one media file in a multipart request, using the `file` field, and supports MP4, MOV, MP3, and WAV extensions without regard to extension casing. The system SHALL reject requests with no file or more than one file.

#### Scenario: Upload supported media
- **WHEN** a client submits exactly one non-empty file with a supported extension
- **THEN** the system accepts the file for upload processing

#### Scenario: Reject multiple files
- **WHEN** a client submits more than one file in a request
- **THEN** the system rejects the request with a client error
- **AND** no file or database records are created

#### Scenario: Reject missing file
- **WHEN** a client submits a request without exactly one file in the `file` field
- **THEN** the system rejects the request with a client error
- **AND** no file or database records are created

#### Scenario: Reject unsupported extension
- **WHEN** a client submits a file whose extension is not MP4, MOV, MP3, or WAV
- **THEN** the system rejects the request with a client error
- **AND** no file or database records are created

#### Scenario: Reject empty file
- **WHEN** a client submits an empty file
- **THEN** the system rejects the request with a client error
- **AND** no file or database records are created

### Requirement: Enforce configured upload size
The system SHALL read the maximum file size in megabytes from `UploadSettings:MaxFileSizeMB` in `appsettings.json` and enforce it before permanently storing the file. Multipart and request-body limits SHALL be derived consistently from this configured file-size limit, account for multipart framing overhead, and allow files up to the configured size.

#### Scenario: Reject oversized upload
- **WHEN** a submitted file exceeds the configured maximum size
- **THEN** the system rejects the request with a client error
- **AND** no file or database records are created

#### Scenario: Enforce configured size limit
- **WHEN** the application is configured with `UploadSettings:MaxFileSizeMB`
- **THEN** the multipart/request-body limits are configured consistently with that file-size limit
- **AND** upload service validation rejects any file exceeding the configured value
- **AND** a file within the configured limit is not rejected solely because multipart framing adds request-body overhead

### Requirement: Validate media content
The system SHALL validate actual media content where practical and SHALL NOT treat a supported filename extension or submitted MIME type alone as proof that the file is a supported media file.

#### Scenario: Reject content that does not match the supported media type
- **WHEN** a file has a supported extension but its content can be inspected and does not match the expected media format
- **THEN** the system rejects the request with a client error
- **AND** no file or database records are created

#### Scenario: Accept supported media content
- **WHEN** a file has a supported extension and its inspectable content matches that media format
- **THEN** the system accepts the file for upload processing

### Requirement: Store uploads outside public web content
The system SHALL store accepted files beneath the application-level `Uploads` directory, outside `wwwroot`, using a unique server-generated filename. The system SHALL never use a user-provided filename as a storage path.

#### Scenario: Store accepted file
- **WHEN** an upload passes validation
- **THEN** the file is stored beneath `Uploads`
- **AND** its storage filename is unique and server-generated
- **AND** the submitted filename is not used as a storage path

### Requirement: Create upload records
For each accepted upload, the system SHALL create one `Transcript`, one associated `MediaFile` metadata record, and one associated `ProcessingJob` record in SQL Server through Entity Framework Core.

#### Scenario: Persist transcript, media metadata, and pending job
- **WHEN** the upload is accepted and persistence succeeds
- **THEN** a transcript record is created
- **AND** media metadata includes the submitted filename, storage path, file type, and file size
- **AND** a processing job is created with type `Transcription` and status `Pending`
- **AND** the upload does not create speaker or transcript-segment records

#### Scenario: Persistence or storage failure
- **WHEN** file storage or database persistence fails
- **THEN** the request does not report success
- **AND** database changes are rolled back so incomplete records are not retained
- **AND** temporary or final files created by the failed request are removed where cleanup is possible
- **AND** cleanup failures are surfaced through the application's error logging

### Requirement: Return created identifiers
The system SHALL return HTTP 201 Created when an upload succeeds, with a JSON response containing exactly the fields `message`, `transcriptId`, `processingJobId`, and `status`. The `status` field SHALL be `Pending`, reflecting the created processing job.

#### Scenario: Successful upload response
- **WHEN** the file and associated records are successfully created
- **THEN** the server responds with HTTP 201 Created
- **AND** the JSON response contains `message`, `transcriptId`, `processingJobId`, and `status`
- **AND** `transcriptId` and `processingJobId` contain the created record identifiers
- **AND** `status` is `Pending`

### Requirement: Defer speaker identification
The upload workflow SHALL defer speaker identification to later transcription processing and SHALL preserve compatibility with the existing speaker and transcript-segment models.

#### Scenario: Upload does not perform diarization
- **WHEN** a media file is uploaded
- **THEN** the upload workflow does not identify speakers or assign speaker labels
- **AND** speaker detection remains a responsibility of a later processing stage
