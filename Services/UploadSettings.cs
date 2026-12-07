namespace Smartsystem.Services;

public sealed class UploadSettings
{
    private const long BytesPerMegabyte = 1024L * 1024L;
    private const long MultipartOverheadBytes = 1024L * 1024L;

    public const string SectionName = "UploadSettings";

    public int MaxFileSizeMB { get; set; }

    public long MaxFileSizeBytes => checked(MaxFileSizeMB * BytesPerMegabyte);

    public long MaxRequestBodySizeBytes =>
        checked(MaxFileSizeBytes + MultipartOverheadBytes);

    public void Validate()
    {
        if (MaxFileSizeMB <= 0)
        {
            throw new InvalidOperationException(
                "UploadSettings:MaxFileSizeMB must be a positive number.");
        }
    }
}
