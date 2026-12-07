# Design: Build transcription and speaker diarization

## Existing Project Context

The application targets .NET 10 and uses ASP.NET Core controllers, SQL Server, and EF Core. `Program.cs` currently registers controllers, `AppDbContext`, and OpenAPI. The project already contains the `Transcript`, `MediaFile`, `ProcessingJob`, `Speaker`, and `TranscriptSegment` models and exposes their sets from `AppDbContext`.

- `ProcessingJob` has `TranscriptId`, `JobType`, `Status`, `ErrorMessage`, `CreatedAt`, `StartedAt`, and `CompletedAt`. The upload flow creates a `Transcription` job in `Pending`.
- `MediaFile` stores the relative file path and metadata; the upload implementation stores files beneath application-root `Uploads`.
- `TranscriptSegment` has `OriginalText`, `CorrectedText`, nullable `StartTime`/`EndTime`, `SequenceNumber`, and nullable `SpeakerId`.
- `Speaker` has `TranscriptId`, `SpeakerLabel`, `DisplayName`, and `IsConfirmed`.
- `Transcript` already has navigation collections for speakers, segments, and media files.

There is no transcription/diarization code, hosted worker, AI component, transcript-read or speaker-name API, or checked-in EF migration in the inspected source. The project references OpenXML but has no Word export implementation. No FFmpeg, Whisper/WhisperX, or pyannote integration was found.

## Goals and Non-goals

### Goals

- Process an uploaded recording after its HTTP upload request has completed.
- Support previously uploaded audio and video files; extract audio from video with FFmpeg.
- Use Whisper/WhisperX for transcription and alignment timestamps, and pyannote.audio for anonymous speaker diarization.
- Persist ordered segments, timestamps, original recognized text, speaker rows, and speaker associations through EF Core.
- Allow the user to assign a real name to a detected speaker and expose that name across all associated segments.
- Track processing state and useful failure messages on the existing job record.

### Non-goals

- Running transcription, FFmpeg, or diarization inside an upload/controller request.
- Inferring real-world identities from voice characteristics.
- Automatically correcting or overwriting recognized text.
- Implementing Word export, a frontend, cloud AI services, or a distributed message broker.

## Proposed Architecture

### ASP.NET Core coordinator

Add a hosted background worker in the web application. It polls SQL Server for `ProcessingJob` rows with `JobType = Transcription` and `Status = Pending`, claims each job with an atomic conditional status update, sets `StartedAt`, and processes jobs independently of the upload request. A claim update must only succeed while the row is still `Pending`, so multiple application instances cannot process the same job concurrently.

The coordinator resolves the media file from the transcript's stored media metadata, verifies that its path remains under the configured upload root, calls the local processor, validates the returned data, and persists results. It owns all SQL access and all `ProcessingJob` status transitions.

### Local AI processor

Add a separately runnable local Python component. It does not access SQL Server. The .NET coordinator calls a versioned loopback-only HTTP contract and supplies the job identifier and a server-generated media storage key. The component resolves that key under a configured, read-only shared media root; it must not accept arbitrary filesystem paths.

The Python component:

1. Uses FFmpeg to extract a normalized audio track from video or prepare uploaded audio for processing.
2. Uses WhisperX (or an explicitly selected Whisper implementation) to recognize speech and align it to word/segment timestamps.
3. Uses pyannote.audio to identify anonymous speaker turns.
4. Aligns diarization turns with recognized segments and returns normalized text segments and anonymous speaker keys.

Suggested request/response shapes:

```json
{
  "jobId": 123,
  "mediaKey": "Uploads/8a1f...mp4"
}
```

```json
{
  "segments": [
    {
      "startSeconds": 1.25,
      "endSeconds": 3.8,
      "text": "Let's begin the meeting.",
      "speakerKey": "speaker-a"
    }
  ],
  "speakers": [
    { "speakerKey": "speaker-a" }
  ]
}
```

The wire contract contains no real-person name. The .NET coordinator assigns transcript-scoped labels in first-appearance order (`Speaker 1`, `Speaker 2`, etc.) and maps each returned speaker key to a `Speaker` row.

## Processing and Persistence Flow

1. The upload endpoint continues to create the existing `Transcript`, `MediaFile`, and `ProcessingJob` records and return without waiting for processing.
2. The background worker claims a pending transcription job and updates its status to `Processing` and `StartedAt`.
3. The worker resolves the existing media record and calls the local processor.
4. Validate that all segments have finite, non-negative timestamps, `endSeconds >= startSeconds`, and usable text. Order segments by start time and assign `SequenceNumber` in that order. Segment text is stored in `OriginalText`; `CorrectedText` remains null.
5. Order anonymous speakers by their first associated segment. Create one `Speaker` per returned key for the transcript, with labels `Speaker 1`, etc., `DisplayName = null`, and `IsConfirmed = false`.
6. Map each segment's speaker key to its transcript-scoped `Speaker.Id`. If diarization cannot confidently associate a segment, keep its `SpeakerId` null rather than assigning an unrelated speaker.
7. In one SQL transaction, insert speakers and segments and update the job to `Completed`, set `CompletedAt`, and clear `ErrorMessage`. Do not expose partial transcript results.
8. On a processing failure, update the job to `Failed`, set `CompletedAt`, and store a concise actionable `ErrorMessage`. Log the exception with job context; do not expose stack traces, secrets, or local filesystem paths through the API.

The existing models can represent the transcript output without duplicating text or introducing a second transcript store. Verify the deployed database schema and migration ownership before deciding whether any migration is required.

## Speaker Naming and Display

Add an API to assign or update `Speaker.DisplayName` for a speaker belonging to a specified transcript and set `IsConfirmed = true`. Validate the speaker/transcript relationship; do not permit assigning a speaker from another transcript by ID.

The transcript read API returns each segment with its speaker label and an effective display value: the confirmed `DisplayName` when present, otherwise the generated `SpeakerLabel`. Because segments reference the `Speaker` row, changing the display name changes the effective display for every associated segment without rewriting segment records. An omitted or cleared name returns display to the generated label and updates confirmation state according to the agreed API contract.

## Job State and Reliability

The normal job progression is `Pending` -> `Processing` -> `Completed` or `Failed`. A worker must use a conditional SQL update when claiming a pending job. Segment/speaker persistence and the `Completed` transition are atomic.

The current job model has no attempt counter or lease/heartbeat field. Define a recovery policy for a worker crash that leaves a job in `Processing` before implementation. If recovery requires additional columns, add a migration only after checking the actual database schema. Do not reset active long-running jobs based only on an arbitrary short timeout.

## Security and Operations

- Bind the Python processor to loopback only; do not expose the AI service publicly.
- Use only server-generated relative media keys, resolve paths under the configured upload root, and mount that media root read-only into the processor.
- Set explicit processor timeouts, concurrency limits, and bounded audio/workspace cleanup behavior.
- Keep model downloads, GPU/CPU requirements, and model/license acceptance as deployment decisions.
- Require the application’s approved authentication/authorization policy before exposing speaker-name changes outside a trusted local environment.

## Open Questions

- Select Whisper/WhisperX and pyannote model versions, supported languages, licensing, and minimum hardware.
- Confirm whether the local processor uses HTTP or a child-process protocol; this design recommends versioned loopback HTTP.
- Define maximum processing duration, worker concurrency, and recovery/retry rules for jobs interrupted while `Processing`.
- Confirm whether `Transcript.Status` should mirror job state or remain the upload lifecycle status; this design treats `ProcessingJob.Status` as authoritative.
- Confirm authentication requirements for transcript reads and speaker-name updates.
