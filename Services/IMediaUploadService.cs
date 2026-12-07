using Microsoft.AspNetCore.Http;
using Smartsystem.DTOs;

namespace Smartsystem.Services;

public interface IMediaUploadService
{
    Task<MediaUploadResponse> UploadAsync(
        IFormFile file,
        CancellationToken cancellationToken);

    Task<StoredMediaStream?> OpenForTranscriptAsync(
        int transcriptId,
        CancellationToken cancellationToken);
}
