using Smartsystem.DTOs;

namespace Smartsystem.Services;

public interface ITranscriptService
{
    Task<TranscriptResponse?> GetTranscriptAsync(
        int transcriptId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TranscriptSegmentResponse>?> GetSegmentsAsync(
        int transcriptId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<SpeakerResponse>?> GetSpeakersAsync(
        int transcriptId,
        CancellationToken cancellationToken);

    Task<SpeakerResponse?> AssignSpeakerNameAsync(
        int transcriptId,
        int speakerId,
        string? displayName,
        CancellationToken cancellationToken);

    Task<TranscriptSegmentResponse?> UpdateCorrectedTextAsync(
        int transcriptId,
        int segmentId,
        string? correctedText,
        CancellationToken cancellationToken);
}
