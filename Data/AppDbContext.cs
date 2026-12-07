using Microsoft.EntityFrameworkCore;
using Smartsystem.Models;

namespace Smartsystem.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Transcript> Transcripts => Set<Transcript>();
    public DbSet<Speaker> Speakers => Set<Speaker>();
    public DbSet<TranscriptSegment> TranscriptSegments => Set<TranscriptSegment>();
    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();
    public DbSet<ProcessingJob> ProcessingJobs => Set<ProcessingJob>();
}