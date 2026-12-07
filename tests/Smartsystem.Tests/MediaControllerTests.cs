using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Smartsystem.Controllers;
using Smartsystem.DTOs;
using Smartsystem.Services;
using Xunit;

namespace Smartsystem.Tests;

public sealed class MediaControllerTests
{
    [Fact]
    public async Task Upload_Returns201AndRequiredJsonFields()
    {
        var service = new RecordingUploadService();
        var controller = new MediaController(service);

        var action = await controller.Upload(CreateFile(), CancellationToken.None);

        var result = Assert.IsAssignableFrom<ObjectResult>(action.Result);
        Assert.Equal(StatusCodes.Status201Created, result.StatusCode);
        var response = Assert.IsType<MediaUploadResponse>(result.Value);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(
            response,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(
            ["message", "transcriptId", "processingJobId", "status"],
            json.RootElement.EnumerateObject()
                .Select(property => property.Name)
                .ToArray());
        Assert.Equal("Pending", json.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Upload_RejectsEmptyFileWithoutCallingService()
    {
        var service = new RecordingUploadService();
        var controller = new MediaController(service);
        using var content = new MemoryStream();
        var file = new FormFile(content, 0, content.Length, "file", "empty.wav");

        var action = await controller.Upload(file, CancellationToken.None);

        var result = Assert.IsType<BadRequestObjectResult>(action.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.Equal(0, service.Calls);
    }

    [Fact]
    public async Task Upload_RejectsMissingFileWithoutCallingService()
    {
        var service = new RecordingUploadService();
        var controller = new MediaController(service);

        var action = await controller.Upload(null!, CancellationToken.None);

        var result = Assert.IsType<BadRequestObjectResult>(action.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.Equal(0, service.Calls);
    }

    [Fact]
    public async Task GetTranscriptFile_EnablesByteRangeRequests()
    {
        var mediaStream = new MemoryStream([1, 2, 3]);
        var service = new RecordingUploadService
        {
            Media = new StoredMediaStream(mediaStream, "audio/wav")
        };
        var controller = new MediaController(service);

        var result = await controller.GetTranscriptFile(12, CancellationToken.None);

        var file = Assert.IsType<FileStreamResult>(result);
        Assert.Same(mediaStream, file.FileStream);
        Assert.Equal("audio/wav", file.ContentType);
        Assert.True(file.EnableRangeProcessing);
    }

    [Fact]
    public async Task GetTranscriptFile_ReturnsNotFoundWhenMediaIsMissing()
    {
        var service = new RecordingUploadService();
        var controller = new MediaController(service);

        var result = await controller.GetTranscriptFile(12, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    private static IFormFile CreateFile()
    {
        var content = new MemoryStream([1]);
        return new FormFile(content, 0, content.Length, "file", "sample.wav")
        {
            Headers = new HeaderDictionary(),
            ContentType = "audio/wav"
        };
    }

    private sealed class RecordingUploadService : IMediaUploadService
    {
        public int Calls { get; private set; }
        public StoredMediaStream? Media { get; init; }

        public Task<MediaUploadResponse> UploadAsync(
            IFormFile file,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(
                new MediaUploadResponse(
                    "Media uploaded successfully",
                    12,
                    34,
                    "Pending"));
        }

        public Task<StoredMediaStream?> OpenForTranscriptAsync(
            int transcriptId,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(Media);
        }
    }
}
