namespace Smartsystem.DTOs;

/// <summary>Request sent to the local AI processor for a claimed transcription job.</summary>
public sealed record TranscriptionProcessorRequest(
    int JobId,
    string MediaKey);

/// <summary>Normalized recognition, alignment, and diarization result from the local processor.</summary>
public sealed record TranscriptionProcessorResponse(
    IReadOnlyList<TranscriptionProcessorSegment> Segments,
    IReadOnlyList<TranscriptionProcessorSpeaker> Speakers);

/// <summary>One timestamped recognition segment with an optional anonymous speaker key.</summary>
public sealed record TranscriptionProcessorSegment(
    double StartSeconds,
    double EndSeconds,
    string Text,
    string? SpeakerKey);

/// <summary>An anonymous diarization identity; it does not identify a real-world person.</summary>
public sealed record TranscriptionProcessorSpeaker(string SpeakerKey);
