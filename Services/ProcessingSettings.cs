namespace Smartsystem.Services;

public sealed class ProcessingSettings
{
    public const string SectionName = "Processing";

    public string ProcessorBaseUrl { get; set; } = "http://127.0.0.1:8002/";

    public int WorkerPollIntervalSeconds { get; set; } = 2;

    public int JobTimeoutMinutes { get; set; } = 480;

    public void Validate()
    {
        if (WorkerPollIntervalSeconds <= 0)
        {
            throw new InvalidOperationException(
                "Processing:WorkerPollIntervalSeconds must be positive.");
        }

        if (JobTimeoutMinutes <= 0)
        {
            throw new InvalidOperationException(
                "Processing:JobTimeoutMinutes must be positive.");
        }

        if (!Uri.TryCreate(ProcessorBaseUrl, UriKind.Absolute, out var processorUri)
            || !processorUri.IsLoopback
            || processorUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Processing:ProcessorBaseUrl must use HTTP or HTTPS on a loopback address.");
        }
    }
}
