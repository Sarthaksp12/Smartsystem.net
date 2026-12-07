namespace Smartsystem.Services;

public sealed class MediaUploadValidationException : Exception
{
    public MediaUploadValidationException(string message)
        : base(message)
    {
    }
}
