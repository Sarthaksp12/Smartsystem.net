# Tasks: Build transcription and speaker diarization

- [ ] 1. Confirm supported languages, Whisper/WhisperX and pyannote model versions/licenses, CPU/GPU requirements, and the local processor transport contract.
- [ ] 2. Inspect the target SQL Server schema and establish migration ownership; add migrations only for approved schema changes needed by job claiming/recovery or persistence.
- [ ] 3. Define versioned .NET/Python request and response contracts for a job ID, generated media key, anonymous speaker keys, and timestamped recognized segments.
- [ ] 4. Create the separate local Python processor with loopback-only access, health reporting, dependency/model configuration, and safe resolution of media keys beneath a read-only upload root.
- [ ] 5. Implement FFmpeg audio extraction and cleanup for supported uploaded audio/video inputs.
- [ ] 6. Implement Whisper/WhisperX recognition and alignment plus pyannote.audio diarization; validate and normalize timestamps, text segments, and anonymous speaker keys.
- [ ] 7. Implement a .NET background worker that atomically claims pending `Transcription` jobs, sets `Processing`/`StartedAt`, limits concurrency, and does not block upload or other HTTP requests.
- [ ] 8. Persist `Speaker` rows and ordered `TranscriptSegment` rows transactionally, assign deterministic labels by first appearance, preserve text in `OriginalText`, and keep `CorrectedText` separate.
- [ ] 9. Complete job-state handling for `Pending`, `Processing`, `Completed`, and `Failed`; store concise actionable `ErrorMessage` values and define recovery for interrupted jobs.
- [ ] 10. Add transcript-reading and transcript-scoped speaker-name APIs; validate ownership, set `DisplayName`/`IsConfirmed`, and return the effective name or generated label for all associated segments.
- [ ] 11. Add focused tests for audio/video extraction contracts, timestamps and speaker alignment, anonymous label ordering, name propagation/fallback, invalid cross-transcript updates, job concurrency/state transitions, and transactional rollback on failure.
- [ ] 12. Document local setup, model downloads/licenses, FFmpeg availability, processor configuration, resource requirements, and operational recovery; verify OpenAPI, build, and tests.

Speaker labels identify distinct voices only. Real-world names are supplied or confirmed by users, and Word export is outside this change.
