using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Smartsystem.Data;
using Smartsystem.DTOs;
using Smartsystem.Models;

namespace Smartsystem.Services;

public sealed class ProcessingJobService : IProcessingJobService
{
    private readonly AppDbContext _dbContext;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<ProcessingJobService> _logger;
    private readonly ProcessingSettings _settings;
    private readonly ITranscriptionProcessorClient _processorClient;

    public ProcessingJobService(
        AppDbContext dbContext,
        IWebHostEnvironment environment,
        IOptions<ProcessingSettings> settings,
        ITranscriptionProcessorClient processorClient,
        ILogger<ProcessingJobService> logger)
    {
        _dbContext = dbContext;
        _environment = environment;
        _settings = settings.Value;
        _processorClient = processorClient;
        _logger = logger;
    }

    public async Task<bool> ProcessNextPendingJobAsync(
        CancellationToken cancellationToken)
    {
        var candidateId = await _dbContext.ProcessingJobs
            .AsNoTracking()
            .Where(job => job.JobType == "Transcription" && job.Status == "Pending")
            .OrderBy(job => job.CreatedAt)
            .ThenBy(job => job.Id)
            .Select(job => (int?)job.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (candidateId is null)
        {
            return false;
        }

        var startedAt = DateTime.UtcNow;
        var claimed = await _dbContext.ProcessingJobs
            .Where(job => job.Id == candidateId
                && job.JobType == "Transcription"
                && job.Status == "Pending")
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, "Processing")
                    .SetProperty(job => job.StartedAt, startedAt)
                    .SetProperty(job => job.CompletedAt, (DateTime?)null)
                    .SetProperty(job => job.ErrorMessage, (string?)null),
                cancellationToken);

        if (claimed == 0)
        {
            return false;
        }

        try
        {
            await ProcessClaimedJobAsync(candidateId.Value, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Unexpected error while processing job {ProcessingJobId}.",
                candidateId.Value);
            await MarkFailedAsync(candidateId.Value, exception);
        }

        return true;
    }

    private async Task ProcessClaimedJobAsync(
        int processingJobId,
        CancellationToken stoppingToken)
    {
        var jobInfo = await _dbContext.ProcessingJobs
            .AsNoTracking()
            .Where(job => job.Id == processingJobId)
            .Select(job => new JobIdentity(job.Id, job.TranscriptId))
            .SingleOrDefaultAsync(stoppingToken)
            ?? throw new InvalidOperationException("The claimed processing job no longer exists.");

        var transcriptUpdated = await _dbContext.Transcripts
            .Where(transcript => transcript.Id == jobInfo.TranscriptId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(transcript => transcript.Status, "Processing")
                    .SetProperty(transcript => transcript.CompletedAt, (DateTime?)null),
                stoppingToken);
        if (transcriptUpdated == 0)
        {
            throw new InvalidOperationException(
                "The transcript associated with the claimed job no longer exists.");
        }

        var mediaPath = await _dbContext.MediaFiles
            .AsNoTracking()
            .Where(file => file.TranscriptId == jobInfo.TranscriptId)
            .OrderBy(file => file.Id)
            .Select(file => file.FilePath)
            .FirstOrDefaultAsync(stoppingToken)
            ?? throw new InvalidOperationException("No uploaded media is associated with this transcript.");

        var fullMediaPath = ResolveMediaPath(mediaPath);
        if (!File.Exists(fullMediaPath))
        {
            throw new FileNotFoundException(
                "The uploaded media file no longer exists.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(_settings.JobTimeoutMinutes));

        var result = await _processorClient.ProcessAsync(
            new TranscriptionProcessorRequest(
                jobInfo.Id,
                ToMediaKey(fullMediaPath)),
            timeout.Token);
        ValidateResult(result);
        await PersistResultAsync(jobInfo, result, stoppingToken);
    }

    private string ResolveMediaPath(string storedPath)
    {
        var contentRoot = Path.GetFullPath(_environment.ContentRootPath);
        var uploadsDirectory = Path.GetFullPath(
            Path.Combine(contentRoot, "Uploads"));
        var fullPath = Path.GetFullPath(Path.Combine(contentRoot, storedPath));
        var relativePath = Path.GetRelativePath(uploadsDirectory, fullPath);
        if (Path.IsPathRooted(relativePath)
            || relativePath == "."
            || relativePath == ".."
            || relativePath.StartsWith(
                $"..{Path.DirectorySeparatorChar}",
                OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The media path is outside the Uploads directory.");
        }

        return fullPath;
    }

    private string ToMediaKey(string fullPath)
    {
        var relativePath = Path.GetRelativePath(
            _environment.ContentRootPath,
            fullPath);
        return relativePath.Replace('\\', '/');
    }

    private static void ValidateResult(TranscriptionProcessorResponse result)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(result.Segments);
        ArgumentNullException.ThrowIfNull(result.Speakers);

        var knownSpeakerKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var speaker in result.Speakers)
        {
            if (string.IsNullOrWhiteSpace(speaker.SpeakerKey)
                || !knownSpeakerKeys.Add(speaker.SpeakerKey))
            {
                throw new InvalidDataException(
                    "The AI processor returned an empty or duplicate speaker key.");
            }
        }

        foreach (var segment in result.Segments)
        {
            if (!double.IsFinite(segment.StartSeconds)
                || !double.IsFinite(segment.EndSeconds)
                || segment.StartSeconds < 0
                || segment.EndSeconds < segment.StartSeconds
                || string.IsNullOrWhiteSpace(segment.Text))
            {
                throw new InvalidDataException(
                    "The AI processor returned invalid segment text or timestamps.");
            }

            if (segment.SpeakerKey is not null
                && !knownSpeakerKeys.Contains(segment.SpeakerKey))
            {
                throw new InvalidDataException(
                    "The AI processor returned a segment with an unknown speaker key.");
            }
        }
    }

    private async Task PersistResultAsync(
        JobIdentity jobInfo,
        TranscriptionProcessorResponse result,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _dbContext.Database
            .BeginTransactionAsync(cancellationToken);

        var job = await _dbContext.ProcessingJobs
            .SingleAsync(item => item.Id == jobInfo.Id, cancellationToken);
        if (job.Status != "Processing")
        {
            throw new InvalidOperationException(
                "The processing job is no longer in the Processing state.");
        }

        var transcript = await _dbContext.Transcripts
            .SingleAsync(item => item.Id == jobInfo.TranscriptId, cancellationToken);

        var firstAppearance = result.Segments
            .Where(segment => segment.SpeakerKey is not null)
            .GroupBy(segment => segment.SpeakerKey!, StringComparer.Ordinal)
            .Select(group => new
            {
                SpeakerKey = group.Key,
                FirstStart = group.Min(segment => segment.StartSeconds)
            })
            .OrderBy(item => item.FirstStart)
            .ThenBy(item => item.SpeakerKey, StringComparer.Ordinal)
            .ToArray();

        var speakers = firstAppearance
            .Select((item, index) => new Speaker
            {
                TranscriptId = jobInfo.TranscriptId,
                SpeakerLabel = $"Speaker {index + 1}",
                DisplayName = null,
                IsConfirmed = false
            })
            .ToArray();
        _dbContext.Speakers.AddRange(speakers);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var speakerIds = firstAppearance
            .Select((item, index) => new { item.SpeakerKey, speakers[index].Id })
            .ToDictionary(item => item.SpeakerKey, item => item.Id, StringComparer.Ordinal);

        var segments = result.Segments
            .Select((segment, index) => new { Segment = segment, Index = index })
            .OrderBy(item => item.Segment.StartSeconds)
            .ThenBy(item => item.Index)
            .Select((item, index) => new TranscriptSegment
            {
                TranscriptId = jobInfo.TranscriptId,
                SpeakerId = item.Segment.SpeakerKey is null
                    ? null
                    : speakerIds[item.Segment.SpeakerKey],
                OriginalText = item.Segment.Text,
                CorrectedText = null,
                StartTime = item.Segment.StartSeconds,
                EndTime = item.Segment.EndSeconds,
                SequenceNumber = index + 1
            })
            .ToArray();
        _dbContext.TranscriptSegments.AddRange(segments);

        var completedAt = DateTime.UtcNow;
        job.Status = "Completed";
        job.CompletedAt = completedAt;
        job.ErrorMessage = null;
        transcript.Status = "Completed";
        transcript.CompletedAt = completedAt;

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task MarkFailedAsync(int processingJobId, Exception exception)
    {
        try
        {
            _dbContext.ChangeTracker.Clear();
            var job = await _dbContext.ProcessingJobs
                .SingleOrDefaultAsync(
                    item => item.Id == processingJobId,
                    CancellationToken.None);
            if (job is null || job.Status == "Completed")
            {
                return;
            }

            job.Status = "Failed";
            job.CompletedAt = DateTime.UtcNow;
            job.ErrorMessage = GetUserSafeError(exception);

            var transcript = await _dbContext.Transcripts
                .SingleOrDefaultAsync(
                    item => item.Id == job.TranscriptId,
                    CancellationToken.None);
            if (transcript is not null)
            {
                transcript.Status = "Failed";
                transcript.CompletedAt = job.CompletedAt;
            }

            await _dbContext.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception persistenceException)
        {
            _logger.LogError(
                persistenceException,
                "Failed to persist failure state for processing job {ProcessingJobId}.",
                processingJobId);
        }
    }

    private static string GetUserSafeError(Exception exception)
    {
        var message = exception switch
        {
            LocalProcessorException => exception.Message,
            HttpRequestException => "The local AI processor could not be reached.",
            OperationCanceledException => "Transcription exceeded the configured processing time limit.",
            FileNotFoundException => exception.Message,
            InvalidDataException => exception.Message,
            DbUpdateException => "Transcript results could not be saved to the database.",
            _ => $"Processing failed ({exception.GetType().Name}). Check the application logs."
        };

        return message.Length <= 1000 ? message : message[..1000];
    }

    private sealed record JobIdentity(int Id, int TranscriptId);
}
