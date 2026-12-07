using Microsoft.EntityFrameworkCore;
using Smartsystem.Data;
using Smartsystem.DTOs;
using Smartsystem.Models;

namespace Smartsystem.Services;

public sealed class TranscriptService : ITranscriptService
{
    private readonly AppDbContext _dbContext;

    public TranscriptService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<TranscriptResponse?> GetTranscriptAsync(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        var transcript = await _dbContext.Transcripts
            .AsNoTracking()
            .AsSplitQuery()
            .Include(item => item.Speakers)
            .Include(item => item.Segments)
                .ThenInclude(segment => segment.Speaker)
            .SingleOrDefaultAsync(
                item => item.Id == transcriptId,
                cancellationToken);

        if (transcript is null)
        {
            return null;
        }

        return new TranscriptResponse(
            transcript.Id,
            transcript.Title,
            transcript.FileName,
            transcript.Status,
            AsUtcOffset(transcript.UploadedAt),
            transcript.CompletedAt is null
                ? null
                : AsUtcOffset(transcript.CompletedAt.Value),
            transcript.Segments
                .OrderBy(segment => segment.SequenceNumber)
                .Select(ToResponse)
                .ToArray(),
            transcript.Speakers
                .OrderBy(speaker => speaker.Id)
                .Select(ToResponse)
                .ToArray());
    }

    public async Task<IReadOnlyList<TranscriptSegmentResponse>?> GetSegmentsAsync(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        if (!await _dbContext.Transcripts
                .AnyAsync(item => item.Id == transcriptId, cancellationToken))
        {
            return null;
        }

        var segments = await _dbContext.TranscriptSegments
            .AsNoTracking()
            .Include(segment => segment.Speaker)
            .Where(segment => segment.TranscriptId == transcriptId)
            .OrderBy(segment => segment.SequenceNumber)
            .ToListAsync(cancellationToken);

        return segments.Select(ToResponse).ToArray();
    }

    public async Task<IReadOnlyList<SpeakerResponse>?> GetSpeakersAsync(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        if (!await _dbContext.Transcripts
                .AnyAsync(item => item.Id == transcriptId, cancellationToken))
        {
            return null;
        }

        var speakers = await _dbContext.Speakers
            .AsNoTracking()
            .Where(speaker => speaker.TranscriptId == transcriptId)
            .OrderBy(speaker => speaker.Id)
            .ToListAsync(cancellationToken);

        return speakers.Select(ToResponse).ToArray();
    }

    public async Task<SpeakerResponse?> AssignSpeakerNameAsync(
        int transcriptId,
        int speakerId,
        string? displayName,
        CancellationToken cancellationToken)
    {
        var speaker = await _dbContext.Speakers
            .SingleOrDefaultAsync(
                item => item.Id == speakerId && item.TranscriptId == transcriptId,
                cancellationToken);

        if (speaker is null)
        {
            return null;
        }

        var normalizedName = string.IsNullOrWhiteSpace(displayName)
            ? null
            : displayName.Trim();
        speaker.DisplayName = normalizedName;
        speaker.IsConfirmed = normalizedName is not null;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToResponse(speaker);
    }

    public async Task<TranscriptSegmentResponse?> UpdateCorrectedTextAsync(
        int transcriptId,
        int segmentId,
        string? correctedText,
        CancellationToken cancellationToken)
    {
        var segment = await _dbContext.TranscriptSegments
            .Include(item => item.Speaker)
            .SingleOrDefaultAsync(
                item => item.Id == segmentId && item.TranscriptId == transcriptId,
                cancellationToken);

        if (segment is null)
        {
            return null;
        }

        segment.CorrectedText = correctedText;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToResponse(segment);
    }

    internal static TranscriptSegmentResponse ToResponse(TranscriptSegment segment)
    {
        var speakerName = segment.Speaker is { IsConfirmed: true }
            && !string.IsNullOrWhiteSpace(segment.Speaker.DisplayName)
                ? segment.Speaker.DisplayName
                : null;
        var speakerLabel = segment.Speaker?.SpeakerLabel;

        return new TranscriptSegmentResponse(
            segment.Id,
            segment.SequenceNumber,
            segment.OriginalText,
            segment.CorrectedText,
            segment.CorrectedText ?? segment.OriginalText,
            segment.StartTime,
            segment.EndTime,
            segment.SpeakerId,
            speakerLabel,
            speakerName);
    }

    private static SpeakerResponse ToResponse(Speaker speaker)
    {
        return new SpeakerResponse(
            speaker.Id,
            speaker.TranscriptId,
            speaker.SpeakerLabel,
            speaker.DisplayName,
            speaker.IsConfirmed);
    }

    private static DateTimeOffset AsUtcOffset(DateTime dateTime)
    {
        var utc = DateTime.SpecifyKind(dateTime, DateTimeKind.Utc);
        return new DateTimeOffset(utc);
    }
}
