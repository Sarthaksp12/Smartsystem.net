using Smartsystem.DTOs;

namespace Smartsystem.Services;

public interface ITranscriptionProcessorClient
{
    Task<TranscriptionProcessorResponse> ProcessAsync(
        TranscriptionProcessorRequest request,
        CancellationToken cancellationToken);
}
