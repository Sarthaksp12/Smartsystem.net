using Microsoft.AspNetCore.Mvc;
using Smartsystem.DTOs;
using Smartsystem.Services;

namespace Smartsystem.Controllers;

[ApiController]
[Route("api/transcripts")]
public sealed class TranscriptController : ControllerBase
{
    private readonly ITranscriptDocumentService _documentService;
    private readonly ITranscriptService _transcriptService;

    public TranscriptController(
        ITranscriptService transcriptService,
        ITranscriptDocumentService documentService)
    {
        _transcriptService = transcriptService;
        _documentService = documentService;
    }

    [HttpGet("{transcriptId:int}", Name = "GetTranscriptById")]
    [ProducesResponseType(typeof(TranscriptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TranscriptResponse>> GetById(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        var transcript = await _transcriptService.GetTranscriptAsync(
            transcriptId,
            cancellationToken);
        return transcript is null ? NotFound() : Ok(transcript);
    }

    [HttpGet("{transcriptId:int}/segments")]
    [ProducesResponseType(typeof(IReadOnlyList<TranscriptSegmentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<TranscriptSegmentResponse>>> GetSegments(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        var segments = await _transcriptService.GetSegmentsAsync(
            transcriptId,
            cancellationToken);
        return segments is null ? NotFound() : Ok(segments);
    }

    [HttpGet("{transcriptId:int}/speakers")]
    [ProducesResponseType(typeof(IReadOnlyList<SpeakerResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<SpeakerResponse>>> GetSpeakers(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        var speakers = await _transcriptService.GetSpeakersAsync(
            transcriptId,
            cancellationToken);
        return speakers is null ? NotFound() : Ok(speakers);
    }

    [HttpPut("{transcriptId:int}/speakers/{speakerId:int}")]
    [ProducesResponseType(typeof(SpeakerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SpeakerResponse>> AssignSpeakerName(
        int transcriptId,
        int speakerId,
        UpdateSpeakerDisplayNameRequest request,
        CancellationToken cancellationToken)
    {
        var speaker = await _transcriptService.AssignSpeakerNameAsync(
            transcriptId,
            speakerId,
            request.DisplayName,
            cancellationToken);
        return speaker is null ? NotFound() : Ok(speaker);
    }

    [HttpPut("{transcriptId:int}/segments/{segmentId:int}/correction")]
    [ProducesResponseType(typeof(TranscriptSegmentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TranscriptSegmentResponse>> UpdateCorrection(
        int transcriptId,
        int segmentId,
        UpdateTranscriptSegmentCorrectionRequest request,
        CancellationToken cancellationToken)
    {
        var segment = await _transcriptService.UpdateCorrectedTextAsync(
            transcriptId,
            segmentId,
            request.CorrectedText,
            cancellationToken);
        return segment is null ? NotFound() : Ok(segment);
    }

    [HttpGet("{transcriptId:int}/export.docx")]
    [Produces(
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportDocx(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        var document = await _documentService.CreateDocxAsync(
            transcriptId,
            cancellationToken);
        return document is null
            ? NotFound()
            : File(
                document,
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                $"transcript-{transcriptId}.docx");
    }
}
