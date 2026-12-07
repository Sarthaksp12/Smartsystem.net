namespace Smartsystem.DTOs;

/// <summary>Sets or clears corrected text without changing the original recognition output.</summary>
public sealed record UpdateTranscriptSegmentCorrectionRequest
{
    /// <summary>The user-provided cleaned text, or null to display the original text again.</summary>
    public string? CorrectedText { get; init; }
}
