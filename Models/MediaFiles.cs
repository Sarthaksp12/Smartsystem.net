namespace Smartsystem.Models;

public class MediaFile
{
    public int Id { get; set; }

    public int TranscriptId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string FilePath { get; set; } = string.Empty;

    public string FileType { get; set; } = string.Empty;

    public long FileSize { get; set; }

    public double? DurationSeconds { get; set; }

    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    // Navigation property
    public Transcript? Transcript { get; set; }
}