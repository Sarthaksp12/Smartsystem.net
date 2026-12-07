namespace Smartsystem.Services;

public interface IProcessingJobService
{
    Task<bool> ProcessNextPendingJobAsync(CancellationToken cancellationToken);
}
