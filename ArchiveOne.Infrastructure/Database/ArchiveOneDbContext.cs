using Microsoft.EntityFrameworkCore;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.Database;

/// <summary>
/// Entity Framework Core database context for ArchiveOne.
/// </summary>
public sealed class ArchiveOneDbContext : DbContext
{
    /// <summary>
    /// Gets or sets the TrackRecords table.
    /// </summary>
    public DbSet<TrackRecord> TrackRecords { get; set; } = null!;

    public ArchiveOneDbContext(DbContextOptions<ArchiveOneDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<TrackRecord>(entity =>
        {
            // Primary key
            entity.HasKey(e => e.Id);

            // Indexes for fast lookup
            entity.HasIndex(e => e.FilePath)
                .IsUnique();

            entity.HasIndex(e => e.FileHash);

            entity.HasIndex(e => e.MusicBrainzRecordingId);

            entity.HasIndex(e => e.MusicBrainzReleaseId);

            entity.HasIndex(e => new { e.Artist, e.Album, e.TrackNumber });

            // Required fields
            entity.Property(e => e.FilePath)
                .IsRequired()
                .HasMaxLength(2048);

            entity.Property(e => e.FileName)
                .IsRequired()
                .HasMaxLength(512);

            entity.Property(e => e.FileExtension)
                .IsRequired()
                .HasMaxLength(10);

            entity.Property(e => e.Title)
                .IsRequired()
                .HasMaxLength(512);

            entity.Property(e => e.Artist)
                .IsRequired()
                .HasMaxLength(512);

            entity.Property(e => e.Album)
                .IsRequired()
                .HasMaxLength(512);

            // Optional fields
            entity.Property(e => e.FileHash)
                .HasMaxLength(64); // SHA-256 hex string

            entity.Property(e => e.DiscId)
                .HasMaxLength(28); // MusicBrainz DiscID

            entity.Property(e => e.MusicBrainzRecordingId)
                .HasMaxLength(36); // UUID

            entity.Property(e => e.MusicBrainzReleaseId)
                .HasMaxLength(36); // UUID

            // Timestamps
            entity.Property(e => e.CreatedAt)
                .IsRequired();

            entity.Property(e => e.LastModified)
                .IsRequired();
        });
    }
}
