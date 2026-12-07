namespace Smartsystem.Models;

public class Speaker
{
    public int Id { get; set; }

    public int TranscriptId { get; set; }

    // Speaker 1, Speaker 2, Speaker 3
    public string SpeakerLabel { get; set; } = string.Empty;

    // Actual participant name
    public string? DisplayName { get; set; }

    // Whether the user confirmed the mapping
    public bool IsConfirmed { get; set; } = false;

    // Navigation property
    public Transcript? Transcript { get; set; }

    public ICollection<TranscriptSegment> Segments { get; set; }
        = new List<TranscriptSegment>();
}