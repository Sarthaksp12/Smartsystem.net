using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Smartsystem.Data;
using Smartsystem.DTOs;
using Smartsystem.Models;
using Smartsystem.Services;
using Xunit;

namespace Smartsystem.Tests;

public sealed class ProcessingJobServiceTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<AppDbContext> _dbOptions = null!;
    private string _contentRoot = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        _dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        await using var dbContext = new AppDbContext(_dbOptions);
        await dbContext.Database.EnsureCreatedAsync();

        _contentRoot = Path.Combine(
            Path.GetTempPath(),
            $"smartsystem-processing-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_contentRoot, "Uploads"));
        await File.WriteAllBytesAsync(
            Path.Combine(_contentRoot, "Uploads", "meeting.wav"),
            [1, 2, 3]);
    }

    public async Task DisposeAsync()
    {
        await _connection.DisposeAsync();
        if (Directory.Exists(_contentRoot))
        {
            Directory.Delete(_contentRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ProcessNextPendingJobAsync_PersistsOrderedSegmentsAndSpeakerLabels()
    {
        var jobId = await SeedPendingJobAsync();
        var processor = new RecordingProcessorClient(
            new TranscriptionProcessorResponse(
                [
                    new(5, 6, "Later speaker.", "speaker-b"),
                    new(1, 2, "First speaker.", "speaker-a"),
                    new(3, 4, "First speaker again.", "speaker-a")
                ],
                [
                    new("speaker-b"),
                    new("speaker-a")
                ]));
        string? statusDuringProcessing = null;
        processor.BeforeReturn = async () =>
        {
            await using var statusContext = new AppDbContext(_dbOptions);
            statusDuringProcessing = await statusContext.Transcripts
                .Select(item => item.Status)
                .SingleAsync();
        };

        await using (var dbContext = new AppDbContext(_dbOptions))
        {
            var service = CreateService(dbContext, processor);
            Assert.True(await service.ProcessNextPendingJobAsync(CancellationToken.None));
        }

        await using var verificationContext = new AppDbContext(_dbOptions);
        var job = await verificationContext.ProcessingJobs.SingleAsync();
        var transcript = await verificationContext.Transcripts.SingleAsync();
        var speakers = await verificationContext.Speakers
            .OrderBy(item => item.SpeakerLabel)
            .ToListAsync();
        var segments = await verificationContext.TranscriptSegments
            .OrderBy(item => item.SequenceNumber)
            .ToListAsync();

        Assert.Equal(jobId, processor.Request!.JobId);
        Assert.Equal("Uploads/meeting.wav", processor.Request.MediaKey);
        Assert.Equal("Processing", statusDuringProcessing);
        Assert.Equal("Completed", job.Status);
        Assert.NotNull(job.StartedAt);
        Assert.NotNull(job.CompletedAt);
        Assert.Equal("Completed", transcript.Status);
        Assert.Equal(["Speaker 1", "Speaker 2"], speakers.Select(item => item.SpeakerLabel));
        Assert.Equal(3, segments.Count);
        Assert.Equal(
            ["First speaker.", "First speaker again.", "Later speaker."],
            segments.Select(item => item.OriginalText));
        Assert.Equal([1d, 3d, 5d], segments.Select(item => item.StartTime));
        Assert.Equal([speakers[0].Id, speakers[0].Id, speakers[1].Id],
            segments.Select(item => item.SpeakerId));
        Assert.All(segments, segment => Assert.Null(segment.CorrectedText));
    }

    [Fact]
    public async Task ProcessNextPendingJobAsync_MarksInvalidProcessorResultFailed()
    {
        await SeedPendingJobAsync();
        var processor = new RecordingProcessorClient(
            new TranscriptionProcessorResponse(
                [new(1, 2, "Unmapped speaker.", "unknown")],
                [new("speaker-a")]));

        await using (var dbContext = new AppDbContext(_dbOptions))
        {
            var service = CreateService(dbContext, processor);
            Assert.True(await service.ProcessNextPendingJobAsync(CancellationToken.None));
        }

        await using var verificationContext = new AppDbContext(_dbOptions);
        var job = await verificationContext.ProcessingJobs.SingleAsync();
        var transcript = await verificationContext.Transcripts.SingleAsync();

        Assert.Equal("Failed", job.Status);
        Assert.Contains("unknown speaker key", job.ErrorMessage);
        Assert.Equal("Failed", transcript.Status);
        Assert.Empty(await verificationContext.Speakers.ToListAsync());
        Assert.Empty(await verificationContext.TranscriptSegments.ToListAsync());
    }

    private async Task<int> SeedPendingJobAsync()
    {
        await using var dbContext = new AppDbContext(_dbOptions);
        var transcript = new Transcript
        {
            Title = "Meeting",
            FileName = "meeting.wav",
            Status = "Uploaded"
        };
        dbContext.Transcripts.Add(transcript);
        await dbContext.SaveChangesAsync();
        dbContext.MediaFiles.Add(new MediaFile
        {
            TranscriptId = transcript.Id,
            FileName = "meeting.wav",
            FilePath = Path.Combine("Uploads", "meeting.wav"),
            FileType = ".wav",
            FileSize = 3
        });
        var job = new ProcessingJob
        {
            TranscriptId = transcript.Id,
            JobType = "Transcription",
            Status = "Pending"
        };
        dbContext.ProcessingJobs.Add(job);
        await dbContext.SaveChangesAsync();
        return job.Id;
    }

    private ProcessingJobService CreateService(
        AppDbContext dbContext,
        RecordingProcessorClient processor)
    {
        return new ProcessingJobService(
            dbContext,
            new TestWebHostEnvironment(_contentRoot),
            Options.Create(new ProcessingSettings()),
            processor,
            NullLogger<ProcessingJobService>.Instance);
    }

    private sealed class RecordingProcessorClient(
        TranscriptionProcessorResponse response) : ITranscriptionProcessorClient
    {
        public TranscriptionProcessorRequest? Request { get; private set; }

        public Func<Task>? BeforeReturn { get; set; }

        public async Task<TranscriptionProcessorResponse> ProcessAsync(
            TranscriptionProcessorRequest request,
            CancellationToken cancellationToken)
        {
            Request = request;
            if (BeforeReturn is not null)
            {
                await BeforeReturn();
            }

            return response;
        }
    }

    private sealed class TestWebHostEnvironment(string contentRoot)
        : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Smartsystem.Tests";

        public IFileProvider ContentRootFileProvider { get; set; } =
            new NullFileProvider();

        public string ContentRootPath { get; set; } = contentRoot;

        public string EnvironmentName { get; set; } = "Testing";

        public string WebRootPath { get; set; } = contentRoot;

        public IFileProvider WebRootFileProvider { get; set; } =
            new NullFileProvider();
    }
}
