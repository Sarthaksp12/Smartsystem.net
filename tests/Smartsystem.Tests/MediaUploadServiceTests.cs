
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Smartsystem.Data;
using Smartsystem.Models;
using Smartsystem.Services;
using Xunit;

namespace Smartsystem.Tests;

public sealed class MediaUploadServiceTests : IAsyncLifetime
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
            $"smartsystem-upload-tests-{Guid.NewGuid():N}");

        Directory.CreateDirectory(_contentRoot);
    }

    public async Task DisposeAsync()
    {
        await _connection.DisposeAsync();

        if (Directory.Exists(_contentRoot))
        {
            Directory.Delete(_contentRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("sample.wav")]
    [InlineData("sample.mp3")]
    [InlineData("sample.mp4")]
    [InlineData("sample.mov")]
    [InlineData("sample.m4a")]
    public async Task UploadAsync_PersistsRecordsAndStoresUnderGeneratedName(
        string fileName)
    {
        await using var dbContext = new AppDbContext(_dbOptions);

        using var content = new MemoryStream(GetValidContent(fileName));

        var file = CreateFile(content, fileName);
        var service = CreateService(dbContext, maxFileSizeMb: 1);

        var response = await service.UploadAsync(
            file,
            CancellationToken.None);

        Assert.Equal("Media uploaded successfully", response.Message);
        Assert.Equal("Pending", response.Status);
        Assert.True(response.TranscriptId > 0);
        Assert.True(response.ProcessingJobId > 0);

        var transcript = await dbContext.Transcripts.SingleAsync();
        var media = await dbContext.MediaFiles.SingleAsync();
        var job = await dbContext.ProcessingJobs.SingleAsync();

        Assert.Equal(transcript.Id, media.TranscriptId);
        Assert.Equal(transcript.Id, job.TranscriptId);
        Assert.Equal("Pending", job.Status);

        Assert.Equal(Path.GetFileName(fileName), media.FileName);
        Assert.False(Path.IsPathRooted(media.FilePath));
        Assert.NotEqual(media.FileName, Path.GetFileName(media.FilePath));

        Assert.True(File.Exists(
            Path.Combine(_contentRoot, media.FilePath)));
    }

    [Fact]
    public async Task OpenForTranscriptAsync_ReturnsUploadedMediaStream()
    {
        await using var dbContext = new AppDbContext(_dbOptions);
        var expectedContent = GetValidContent("sample.wav");
        using var content = new MemoryStream(expectedContent);
        var service = CreateService(dbContext, maxFileSizeMb: 1);
        var upload = await service.UploadAsync(
            CreateFile(content, "sample.wav"),
            CancellationToken.None);

        var media = await service.OpenForTranscriptAsync(
            upload.TranscriptId,
            CancellationToken.None);

        Assert.NotNull(media);
        Assert.Equal("audio/wav", media.ContentType);
        Assert.True(media.Content.CanSeek);
        await using (media.Content)
        {
            using var actualContent = new MemoryStream();
            await media.Content.CopyToAsync(actualContent);
            Assert.Equal(expectedContent, actualContent.ToArray());
        }
    }

    [Fact]
    public async Task OpenForTranscriptAsync_ReturnsNullWhenTranscriptHasNoMedia()
    {
        await using var dbContext = new AppDbContext(_dbOptions);
        var service = CreateService(dbContext, maxFileSizeMb: 1);

        var media = await service.OpenForTranscriptAsync(
            transcriptId: 12,
            CancellationToken.None);

        Assert.Null(media);
    }

    [Fact]
    public async Task OpenForTranscriptAsync_RejectsPathsOutsideUploads()
    {
        await using var dbContext = new AppDbContext(_dbOptions);
        using var content = new MemoryStream(GetValidContent("sample.wav"));
        var service = CreateService(dbContext, maxFileSizeMb: 1);
        var upload = await service.UploadAsync(
            CreateFile(content, "sample.wav"),
            CancellationToken.None);

        var mediaRecord = await dbContext.MediaFiles.SingleAsync();
        mediaRecord.FilePath = Path.Combine("Uploads", "..", "outside.wav");
        await dbContext.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.OpenForTranscriptAsync(
                upload.TranscriptId,
                CancellationToken.None));
    }

    [Fact]
    public async Task UploadAsync_RejectsSupportedExtensionWithMismatchedContent()
    {
        await using var dbContext = new AppDbContext(_dbOptions);

        using var content = new MemoryStream(
            "not-a-wav-file"u8.ToArray());

        var file = CreateFile(content, "sample.wav");
        var service = CreateService(dbContext, maxFileSizeMb: 1);

        await Assert.ThrowsAsync<MediaUploadValidationException>(
            () => service.UploadAsync(file, CancellationToken.None));

        Assert.Empty(await dbContext.Transcripts.ToListAsync());
        Assert.Empty(GetUploadFiles());
    }

    [Fact]
    public async Task UploadAsync_RejectsFilesLargerThanConfiguredLimit()
    {
        await using var dbContext = new AppDbContext(_dbOptions);

        var bytes = new byte[1024 * 1024 + 1];

        "RIFF"u8.CopyTo(bytes);
        "WAVE"u8.CopyTo(bytes.AsSpan(8));

        using var content = new MemoryStream(bytes);

        var file = CreateFile(content, "large.wav");
        var service = CreateService(dbContext, maxFileSizeMb: 1);

        await Assert.ThrowsAsync<MediaUploadValidationException>(
            () => service.UploadAsync(file, CancellationToken.None));

        Assert.Empty(await dbContext.Transcripts.ToListAsync());
        Assert.Empty(GetUploadFiles());
    }

    [Fact]
    public async Task UploadAsync_RollsBackRecordsAndRemovesFileWhenDatabaseSaveFails()
    {
        await using var dbContext =
            new FailingSecondSaveDbContext(_dbOptions);

        using var content = new MemoryStream(
            GetValidContent("sample.wav"));

        var file = CreateFile(content, "sample.wav");
        var service = CreateService(dbContext, maxFileSizeMb: 1);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UploadAsync(file, CancellationToken.None));

        await using var verificationContext =
            new AppDbContext(_dbOptions);

        Assert.Empty(await verificationContext.Transcripts.ToListAsync());
        Assert.Empty(await verificationContext.MediaFiles.ToListAsync());
        Assert.Empty(await verificationContext.ProcessingJobs.ToListAsync());

        Assert.Empty(GetUploadFiles());
    }

    private MediaUploadService CreateService(
        AppDbContext dbContext,
        int maxFileSizeMb)
    {
        return new MediaUploadService(
            dbContext,
            new TestWebHostEnvironment(_contentRoot),
            Options.Create(new UploadSettings
            {
                MaxFileSizeMB = maxFileSizeMb
            }),
            NullLogger<MediaUploadService>.Instance);
    }

    private string[] GetUploadFiles()
    {
        var uploadDirectory = Path.Combine(_contentRoot, "Uploads");

        return Directory.Exists(uploadDirectory)
            ? Directory.GetFiles(uploadDirectory)
            : [];
    }

    private static IFormFile CreateFile(
        Stream content,
        string fileName)
    {
        return new FormFile(
            content,
            0,
            content.Length,
            "file",
            fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/octet-stream"
        };
    }

    private static byte[] GetValidContent(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        return extension switch
        {
            ".wav" =>
            [
                .. "RIFF"u8,
                4, 0, 0, 0,
                .. "WAVE"u8,
                0, 0, 0, 0
            ],

            ".mp3" =>
            [
                0xff, 0xfb, 0x90, 0x64,
                0, 0, 0, 0, 0, 0, 0, 0
            ],

            ".mp4" or ".mov" or ".m4a" =>
            [
                0, 0, 0, 16,
                .. "ftyp"u8,
                .. "isom"u8,
                0, 0, 0, 0
            ],

            _ => throw new ArgumentOutOfRangeException(nameof(fileName))
        };
    }

    private sealed class FailingSecondSaveDbContext(
        DbContextOptions<AppDbContext> options)
        : AppDbContext(options)
    {
        private int _saveCount;

        public override Task<int> SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            _saveCount++;

            if (_saveCount == 2)
            {
                throw new InvalidOperationException(
                    "Simulated database failure.");
            }

            return base.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed class TestWebHostEnvironment(string contentRoot)
        : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } =
            "Smartsystem.Tests";

        public IFileProvider ContentRootFileProvider { get; set; } =
            new NullFileProvider();

        public string ContentRootPath { get; set; } = contentRoot;

        public string EnvironmentName { get; set; } = "Testing";

        public string WebRootPath { get; set; } = contentRoot;

        public IFileProvider WebRootFileProvider { get; set; } =
            new NullFileProvider();
    }
}
