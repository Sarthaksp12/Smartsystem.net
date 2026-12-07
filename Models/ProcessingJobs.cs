namespace Smartsystem.Models;

public class ProcessingJob
{
    public int Id { get; set; }

    public int TranscriptId { get; set; }

    public string JobType { get; set; } = "Transcription";

    public string Status { get; set; } = "Pending";

    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }
}