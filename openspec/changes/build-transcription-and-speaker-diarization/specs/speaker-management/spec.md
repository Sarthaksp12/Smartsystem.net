# Speaker management

## ADDED Requirements

### Requirement: Identify anonymous speakers per transcript
The system SHALL use diarization output to create transcript-scoped speaker records with generated labels such as `Speaker 1`, `Speaker 2`, and `Speaker 3`. Diarization SHALL identify distinct voices only; it SHALL NOT claim to know the speakers' real-world names.

#### Scenario: Create labels in first-appearance order
- **GIVEN** a processed recording with multiple diarized speaker keys
- **WHEN** the worker persists the processing result
- **THEN** it creates one `Speaker` record per detected key for that transcript
- **AND** assigns deterministic labels in order of first appearance
- **AND** leaves `DisplayName` unset and `IsConfirmed` false

#### Scenario: Associate segments with diarized speakers
- **GIVEN** a recognized segment that maps to a diarized speaker
- **WHEN** the worker persists the segment
- **THEN** `TranscriptSegment.SpeakerId` references that transcript's matching `Speaker.Id`
- **AND** segments without a reliable speaker match retain a null speaker association

#### Scenario: Keep speaker identity transcript-scoped
- **GIVEN** speakers and segments from multiple transcripts
- **WHEN** a speaker is created or assigned to a segment
- **THEN** the speaker association belongs to the same transcript as the segment

### Requirement: Allow users to assign real names
The system SHALL allow an authorized user to assign or update a real display name for a speaker belonging to a transcript. It SHALL NOT infer or automatically assign real names from voice diarization.

#### Scenario: Assign a real name
- **GIVEN** a detected speaker associated with a transcript
- **WHEN** an authorized user assigns a non-empty display name
- **THEN** the system stores it in `Speaker.DisplayName`
- **AND** sets `Speaker.IsConfirmed` to true

#### Scenario: Reject cross-transcript speaker assignment
- **GIVEN** a speaker ID that does not belong to the requested transcript
- **WHEN** a user attempts to update that speaker through the transcript-scoped API
- **THEN** the system rejects the request
- **AND** leaves both transcripts unchanged

#### Scenario: Clear a user-assigned name
- **GIVEN** a speaker with a confirmed display name
- **WHEN** an authorized user clears that name
- **THEN** the system removes the display name
- **AND** returns the speaker's display to its generated label

### Requirement: Display speaker names consistently across segments
The system SHALL display a confirmed speaker `DisplayName` for every associated transcript segment; when no confirmed name exists, it SHALL display the generated `SpeakerLabel`.

#### Scenario: Display a newly assigned name across all segments
- **GIVEN** multiple segments reference the same speaker
- **WHEN** the user assigns a display name to that speaker
- **THEN** transcript reads show the assigned name for every associated segment
- **AND** the system does not need to rewrite each segment's speaker association

#### Scenario: Fall back to generated label
- **GIVEN** a segment references a speaker without a confirmed display name
- **WHEN** the transcript is read
- **THEN** the displayed speaker value is the generated `SpeakerLabel`
