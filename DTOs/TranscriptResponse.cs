namespace Smartsystem.DTOs;

/// <summary>Transcript metadata and its persisted transcript content.</summary>
public sealed record TranscriptResponse(
    int Id,
    string Title,
    string FileName,
    string Status,
    DateTimeOffset UploadedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<TranscriptSegmentResponse> Segments,
    IReadOnlyList<SpeakerResponse> Speakers);

/// <summary>A transcript segment with raw, corrected, and display-ready text.</summary>
public sealed record TranscriptSegmentResponse(
    int Id,
    int SequenceNumber,
    string OriginalText,
    string? CorrectedText,
    string DisplayText,
    double? StartTime,
    double? EndTime,
    int? SpeakerId,
    string? SpeakerLabel,
    string? SpeakerDisplayName);

/// <summary>A speaker detected for a single transcript.</summary>
public sealed record SpeakerResponse(
    int Id,
    int TranscriptId,
    string SpeakerLabel,
    string? DisplayName,
    bool IsConfirmed);
