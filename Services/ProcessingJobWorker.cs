using Microsoft.Extensions.Options;

namespace Smartsystem.Services;

public sealed class ProcessingJobWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ProcessingJobWorker> _logger;
    private readonly ProcessingSettings _settings;

    public ProcessingJobWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<ProcessingSettings> settings,
        ILogger<ProcessingJobWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _settings = settings.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var jobService = scope.ServiceProvider
                    .GetRequiredService<IProcessingJobService>();
                var processed = await jobService.ProcessNextPendingJobAsync(stoppingToken);

                if (!processed)
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(_settings.WorkerPollIntervalSeconds),
                        stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "The transcription job worker iteration failed.");
                await Task.Delay(
                    TimeSpan.FromSeconds(_settings.WorkerPollIntervalSeconds),
                    stoppingToken);
            }
        }
    }
}
