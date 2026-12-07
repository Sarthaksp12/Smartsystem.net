using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.EntityFrameworkCore;
using Smartsystem.Data;
using Smartsystem.Models;

namespace Smartsystem.Services;

public sealed class TranscriptDocumentService : ITranscriptDocumentService
{
    private readonly AppDbContext _dbContext;

    public TranscriptDocumentService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<byte[]?> CreateDocxAsync(
        int transcriptId,
        CancellationToken cancellationToken)
    {
        var transcript = await _dbContext.Transcripts
            .AsNoTracking()
            .Include(item => item.Segments)
                .ThenInclude(segment => segment.Speaker)
            .SingleOrDefaultAsync(
                item => item.Id == transcriptId,
                cancellationToken);

        if (transcript is null)
        {
            return null;
        }

        using var output = new MemoryStream();
        using (var document = WordprocessingDocument.Create(
                   output,
                   WordprocessingDocumentType.Document,
                   true))
        {
            var mainPart = document.AddMainDocumentPart();
            var body = new Body();
            mainPart.Document = new Document(body);
            body.Append(CreateParagraph(transcript.Title, bold: true));

            foreach (var segment in transcript.Segments
                         .OrderBy(item => item.SequenceNumber))
            {
                var start = FormatTimestamp(segment.StartTime);
                var end = FormatTimestamp(segment.EndTime);
                var speaker = GetSpeakerDisplayName(segment.Speaker);
                var text = segment.CorrectedText ?? segment.OriginalText;
                var line = $"[{start} - {end}]";
                if (speaker is not null)
                {
                    line += $" {speaker}:";
                }

                line += $" {text}";
                body.Append(CreateParagraph(line));
            }

            mainPart.Document.Save();
        }

        return output.ToArray();
    }

    private static Paragraph CreateParagraph(string value, bool bold = false)
    {
        var run = new Run(new Text(value)
        {
            Space = SpaceProcessingModeValues.Preserve
        });
        if (bold)
        {
            run.RunProperties = new RunProperties(new Bold());
        }

        return new Paragraph(run);
    }

    private static string? GetSpeakerDisplayName(Speaker? speaker)
    {
        if (speaker is null)
        {
            return null;
        }

        return speaker.IsConfirmed
            && !string.IsNullOrWhiteSpace(speaker.DisplayName)
                ? speaker.DisplayName
                : speaker.SpeakerLabel;
    }

    private static string FormatTimestamp(double? seconds)
    {
        if (seconds is null || !double.IsFinite(seconds.Value) || seconds.Value < 0)
        {
            return "--:--:--.---";
        }

        var timestamp = TimeSpan.FromSeconds(seconds.Value);
        return $"{(int)timestamp.TotalHours:00}:{timestamp.Minutes:00}:{timestamp.Seconds:00}.{timestamp.Milliseconds:000}";
    }
}
