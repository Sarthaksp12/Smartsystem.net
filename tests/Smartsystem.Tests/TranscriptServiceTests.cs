using DocumentFormat.OpenXml.Packaging;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smartsystem.Data;
using Smartsystem.Models;
using Smartsystem.Services;
using Xunit;

namespace Smartsystem.Tests;

public sealed class TranscriptServiceTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private AppDbContext _dbContext = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;
        _dbContext = new AppDbContext(options);
        await _dbContext.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task AssignSpeakerNameAsync_PropagatesNameToEveryAssociatedSegment()
    {
        var (transcript, speaker, firstSegment, secondSegment) = await SeedTranscriptAsync();
        var service = new TranscriptService(_dbContext);

        var updated = await service.AssignSpeakerNameAsync(
            transcript.Id,
            speaker.Id,
            "  Alice Example  ",
            CancellationToken.None);
        var segments = await service.GetSegmentsAsync(
            transcript.Id,
            CancellationToken.None);

        Assert.NotNull(updated);
        Assert.Equal("Alice Example", updated.DisplayName);
        Assert.True(updated.IsConfirmed);
        Assert.NotNull(segments);
        Assert.Equal(2, segments.Count);
        Assert.All(
            segments,
            segment => Assert.Equal("Alice Example", segment.SpeakerDisplayName));
        Assert.Equal(firstSegment.Id, segments[0].Id);
        Assert.Equal(secondSegment.Id, segments[1].Id);
    }

    [Fact]
    public async Task AssignSpeakerNameAsync_RejectsSpeakerFromAnotherTranscript()
    {
        var (transcript, _, _, _) = await SeedTranscriptAsync();
        var otherTranscript = new Transcript
        {
            Title = "Other",
            FileName = "other.wav"
        };
        var foreignSpeaker = new Speaker
        {
            Transcript = otherTranscript,
            SpeakerLabel = "Speaker 1"
        };
        _dbContext.Add(otherTranscript);
        _dbContext.Add(foreignSpeaker);
        await _dbContext.SaveChangesAsync();

        var result = await new TranscriptService(_dbContext)
            .AssignSpeakerNameAsync(
                transcript.Id,
                foreignSpeaker.Id,
                "Not Alice",
                CancellationToken.None);

        Assert.Null(result);
        Assert.Null((await _dbContext.Speakers.FindAsync(foreignSpeaker.Id))!.DisplayName);
    }

    [Fact]
    public async Task UpdateCorrectedTextAsync_PreservesOriginalText()
    {
        var (transcript, _, segment, _) = await SeedTranscriptAsync();
        var service = new TranscriptService(_dbContext);

        var updated = await service.UpdateCorrectedTextAsync(
            transcript.Id,
            segment.Id,
            "We can begin the meeting.",
            CancellationToken.None);

        Assert.NotNull(updated);
        Assert.Equal("We can begin meeting.", updated.OriginalText);
        Assert.Equal("We can begin the meeting.", updated.CorrectedText);
        Assert.Equal(updated.CorrectedText, updated.DisplayText);
        Assert.Equal(
            "We can begin meeting.",
            (await _dbContext.TranscriptSegments.FindAsync(segment.Id))!.OriginalText);
    }

    [Fact]
    public async Task CreateDocxAsync_IncludesTimestampsAndAssignedSpeakerName()
    {
        var (transcript, speaker, segment, _) = await SeedTranscriptAsync();
        speaker.DisplayName = "Alice Example";
        speaker.IsConfirmed = true;
        segment.CorrectedText = "We can begin the meeting.";
        await _dbContext.SaveChangesAsync();

        var bytes = await new TranscriptDocumentService(_dbContext)
            .CreateDocxAsync(transcript.Id, CancellationToken.None);

        var documentBytes = Assert.IsType<byte[]>(bytes);
        using var stream = new MemoryStream(documentBytes);
        using var document = WordprocessingDocument.Open(stream, false);
        var text = document.MainDocumentPart!.Document.Body!.InnerText;
        Assert.Contains("00:00:01.250 - 00:00:03.800", text);
        Assert.Contains("Alice Example", text);
        Assert.Contains("We can begin the meeting.", text);
    }

    private async Task<(Transcript Transcript, Speaker Speaker, TranscriptSegment First, TranscriptSegment Second)>
        SeedTranscriptAsync()
    {
        var transcript = new Transcript
        {
            Title = "Team meeting",
            FileName = "meeting.mp4",
            Status = "Completed",
            UploadedAt = DateTime.UtcNow,
            CompletedAt = DateTime.UtcNow
        };
        var speaker = new Speaker
        {
            Transcript = transcript,
            SpeakerLabel = "Speaker 1"
        };
        var firstSegment = new TranscriptSegment
        {
            Transcript = transcript,
            Speaker = speaker,
            OriginalText = "We can begin meeting.",
            StartTime = 1.25,
            EndTime = 3.8,
            SequenceNumber = 1
        };
        var secondSegment = new TranscriptSegment
        {
            Transcript = transcript,
            Speaker = speaker,
            OriginalText = "The agenda is ready.",
            StartTime = 4,
            EndTime = 6,
            SequenceNumber = 2
        };
        _dbContext.Add(transcript);
        _dbContext.Add(speaker);
        _dbContext.AddRange(firstSegment, secondSegment);
        await _dbContext.SaveChangesAsync();
        return (transcript, speaker, firstSegment, secondSegment);
    }
}
