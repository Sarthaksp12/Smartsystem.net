namespace Smartsystem.Services;

public interface ITranscriptDocumentService
{
    Task<byte[]?> CreateDocxAsync(
        int transcriptId,
        CancellationToken cancellationToken);
}
