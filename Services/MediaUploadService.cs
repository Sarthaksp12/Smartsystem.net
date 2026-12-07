
using System.Buffers;
using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Smartsystem.Data;
using Smartsystem.DTOs;
using Smartsystem.Models;

namespace Smartsystem.Services;

public sealed class MediaUploadService : IMediaUploadService
{
    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4",
            ".mov",
            ".mp3",
            ".wav",
            ".m4a"
        };

    private readonly AppDbContext _dbContext;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<MediaUploadService> _logger;
    private readonly UploadSettings _settings;

    public MediaUploadService(
        AppDbContext dbContext,
        IWebHostEnvironment environment,
        IOptions<UploadSettings> settings,
        ILogger<MediaUploadService> logger)
    {
        _dbContext = dbContext;
        _environment = environment;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<MediaUploadResponse> UploadAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file.Length <= 0)
        {
            throw new MediaUploadValidationException("The uploaded file is empty.");
        }

        if (file.Length > _settings.MaxFileSizeBytes)
        {
            throw new MediaUploadValidationException(
                $"The uploaded file exceeds the {_settings.MaxFileSizeMB} MB limit.");
        }

        var extension = Path.GetExtension(file.FileName);

        if (!SupportedExtensions.Contains(extension))
        {
            throw new MediaUploadValidationException(
                "Only MP4, MOV, M4A, MP3, and WAV files are supported.");
        }

        var originalFileName = Path.GetFileName(file.FileName);
        var uploadDirectory = Path.Combine(_environment.ContentRootPath, "Uploads");

        Directory.CreateDirectory(uploadDirectory);

        string? temporaryPath = null;
        string? finalPath = null;

        try
        {
            await using var source = file.OpenReadStream();

            var signature = new byte[12];

            var signatureLength = await ReadPrefixAsync(
                source,
                signature,
                cancellationToken);

            if (!HasSupportedContent(
                    extension,
                    signature.AsSpan(0, signatureLength)))
            {
                throw new MediaUploadValidationException(
                    "The file content does not match its supported media extension.");
            }

            var storageName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";

            var candidateTemporaryPath = Path.Combine(
                uploadDirectory,
                $".{Guid.NewGuid():N}.upload");

            var candidateFinalPath = Path.Combine(
                uploadDirectory,
                storageName);

            await using (var destination = new FileStream(
                candidateTemporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                temporaryPath = candidateTemporaryPath;

                await CopyValidatedContentAsync(
                    source,
                    destination,
                    signature.AsMemory(0, signatureLength),
                    file.Length,
                    cancellationToken);

                await destination.FlushAsync(cancellationToken);
            }

            var transcript = new Transcript
            {
                Title = Path.GetFileNameWithoutExtension(originalFileName),
                FileName = originalFileName,
                Status = "Uploaded",
                UploadedAt = DateTime.UtcNow
            };

            await using var transaction = await _dbContext.Database
                .BeginTransactionAsync(
                    IsolationLevel.ReadCommitted,
                    cancellationToken);

            try
            {
                _dbContext.Transcripts.Add(transcript);

                await _dbContext.SaveChangesAsync(cancellationToken);

                _dbContext.MediaFiles.Add(new MediaFile
                {
                    TranscriptId = transcript.Id,
                    FileName = originalFileName,
                    FilePath = Path.Combine("Uploads", storageName),
                    FileType = extension.ToLowerInvariant(),
                    FileSize = file.Length,
                    UploadedAt = DateTime.UtcNow
                });

                var processingJob = new ProcessingJob
                {
                    TranscriptId = transcript.Id,
                    JobType = "Transcription",
                    Status = "Pending",
                    CreatedAt = DateTime.UtcNow
                };

                _dbContext.ProcessingJobs.Add(processingJob);

                await _dbContext.SaveChangesAsync(cancellationToken);

                File.Move(candidateTemporaryPath, candidateFinalPath);

                temporaryPath = null;
                finalPath = candidateFinalPath;

                await transaction.CommitAsync(cancellationToken);

                return new MediaUploadResponse(
                    "Media uploaded successfully",
                    transcript.Id,
                    processingJob.Id,
                    processingJob.Status);
            }
            catch (Exception exception)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch (Exception rollbackException)
                {
                    _logger.LogError(
                        rollbackException,
                        "Failed to roll back media upload database transaction.");
                }

                _logger.LogError(
                    exception,
                    "Media upload persistence failed.");

                throw;
            }
        }
        catch
        {
            CleanupFile(temporaryPath);
            CleanupFile(finalPath);
            throw;
        }
    }

    public async Task<StoredMediaStream?> OpenForTranscriptAsync(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        var media = await _dbContext.MediaFiles
            .AsNoTracking()
            .Where(file => file.TranscriptId == transcriptId)
            .OrderBy(file => file.Id)
            .Select(file => new { file.FileName, file.FilePath })
            .FirstOrDefaultAsync(cancellationToken);

        if (media is null)
        {
            return null;
        }

        var fullPath = ResolveStoredUploadPath(media.FilePath);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        return new StoredMediaStream(stream, GetContentType(media.FileName));
    }

    private string ResolveStoredUploadPath(string storedPath)
    {
        var contentRoot = Path.GetFullPath(_environment.ContentRootPath);
        var uploadsRoot = Path.GetFullPath(
            Path.Combine(contentRoot, "Uploads"));
        var fullPath = Path.GetFullPath(
            Path.Combine(contentRoot, storedPath));
        var relativePath = Path.GetRelativePath(uploadsRoot, fullPath);
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (Path.IsPathRooted(relativePath)
            || relativePath is "." or ".."
            || relativePath.StartsWith(
                $"..{Path.DirectorySeparatorChar}",
                comparison))
        {
            throw new InvalidOperationException(
                "The stored media path is outside the Uploads directory.");
        }

        return fullPath;
    }

    private static string GetContentType(string fileName)
    {
        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".mp4" => "video/mp4",
            ".mov" => "video/quicktime",
            ".m4a" => "audio/mp4",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            _ => "application/octet-stream"
        };
    }

    private void CleanupFile(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (IOException exception)
        {
            _logger.LogError(
                exception,
                "Failed to remove upload file {Path}.",
                path);
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogError(
                exception,
                "Failed to remove upload file {Path}.",
                path);
        }
    }

    private static async Task<int> ReadPrefixAsync(
        Stream source,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        var bytesRead = 0;

        while (bytesRead < buffer.Length)
        {
            var read = await source.ReadAsync(
                buffer[bytesRead..],
                cancellationToken);

            if (read == 0)
            {
                break;
            }

            bytesRead += read;
        }

        return bytesRead;
    }

    private async Task CopyValidatedContentAsync(
        Stream source,
        Stream destination,
        ReadOnlyMemory<byte> prefix,
        long declaredLength,
        CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(81920);

        long copied = 0;

        try
        {
            await destination.WriteAsync(prefix, cancellationToken);

            copied += prefix.Length;

            while (true)
            {
                var read = await source.ReadAsync(
                    buffer.AsMemory(),
                    cancellationToken);

                if (read == 0)
                {
                    break;
                }

                copied += read;

                if (copied > _settings.MaxFileSizeBytes)
                {
                    throw new MediaUploadValidationException(
                        $"The uploaded file exceeds {_settings.MaxFileSizeMB} MB limit.");
                }

                await destination.WriteAsync(
                    buffer.AsMemory(0, read),
                    cancellationToken);
            }

            if (copied != declaredLength)
            {
                throw new IOException(
                    "The uploaded file length changed while it was being stored.");
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static bool HasSupportedContent(
        string extension,
        ReadOnlySpan<byte> content)
    {
        // MP4, MOV and M4A container validation
        if (extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".mov", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".m4a", StringComparison.OrdinalIgnoreCase))
        {
            return content.Length >= 8
                && content.Slice(4, 4).SequenceEqual("ftyp"u8);
        }

        // WAV validation
        if (extension.Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            return content.Length >= 12
                && content[..4].SequenceEqual("RIFF"u8)
                && content.Slice(8, 4).SequenceEqual("WAVE"u8);
        }

        // MP3 validation
        if (extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
        {
            return IsMp3Content(content);
        }

        return false;
    }

    private static bool IsMp3Content(ReadOnlySpan<byte> content)
    {
        if (content.Length >= 10
            && content[..3].SequenceEqual("ID3"u8))
        {
            return content[3] is >= 2 and <= 4
                && content[4] != byte.MaxValue
                && (content[6] & 0x80) == 0
                && (content[7] & 0x80) == 0
                && (content[8] & 0x80) == 0
                && (content[9] & 0x80) == 0;
        }

        if (content.Length < 3
            || content[0] != 0xff
            || (content[1] & 0xe0) != 0xe0)
        {
            return false;
        }

        var layer = (content[1] >> 1) & 0x03;
        var bitrateIndex = (content[2] >> 4) & 0x0f;
        var sampleRateIndex = (content[2] >> 2) & 0x03;

        return layer == 0x01
            && bitrateIndex is > 0 and < 0x0f
            && sampleRateIndex != 0x03;
    }
}
