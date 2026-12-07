namespace Smartsystem.Models;

public class TranscriptSegment
{
    public int Id { get; set; }

    public int TranscriptId { get; set; }

    public int? SpeakerId { get; set; }

    // Original speech recognition output
    public string OriginalText { get; set; } = string.Empty;

    // Corrected transcript
    public string? CorrectedText { get; set; }

    // Audio timestamps in seconds
    public double? StartTime { get; set; }

    public double? EndTime { get; set; }

    public int SequenceNumber { get; set; }

    // Navigation properties
    public Transcript? Transcript { get; set; }

    public Speaker? Speaker { get; set; }
}