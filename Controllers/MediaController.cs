
using Microsoft.AspNetCore.Mvc;
using Smartsystem.DTOs;
using Smartsystem.Services;

namespace Smartsystem.Controllers;

[ApiController]
[Route("api/media")]
public sealed class MediaController : ControllerBase
{
    private readonly IMediaUploadService _mediaUploadService;

    public MediaController(IMediaUploadService mediaUploadService)
    {
        _mediaUploadService = mediaUploadService;
    }

    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(
        typeof(MediaUploadResponse),
        StatusCodes.Status201Created)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MediaUploadResponse>> Upload(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Please select a valid audio or video file.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        try
        {
            var response = await _mediaUploadService.UploadAsync(
                file,
                cancellationToken);

            return StatusCode(
                StatusCodes.Status201Created,
                response);
        }
        catch (MediaUploadValidationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
    }

    [HttpGet("transcripts/{transcriptId:int}/file")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status206PartialContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTranscriptFile(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        var media = await _mediaUploadService.OpenForTranscriptAsync(
            transcriptId,
            cancellationToken);

        return media is null
            ? NotFound()
            : File(
                media.Content,
                media.ContentType,
                enableRangeProcessing: true);
    }
}
