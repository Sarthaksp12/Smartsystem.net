namespace Smartsystem.Models;

public class Transcript
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string Status { get; set; } = "Uploaded";

    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    public DateTime? CompletedAt { get; set; }

    // Navigation properties
    public ICollection<Speaker> Speakers { get; set; }
        = new List<Speaker>();

    public ICollection<TranscriptSegment> Segments { get; set; }
        = new List<TranscriptSegment>();

    public ICollection<MediaFile> MediaFiles { get; set; }
        = new List<MediaFile>();
}