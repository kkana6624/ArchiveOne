using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Database;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ArchiveOne.Tests.Infrastructure.Database;

public sealed class SqliteCompatibilityTests
{
    [Fact]
    public async Task NativeSqliteProvider_ShouldRoundTripAnArchiveTrack()
    {
        // Exercise the shipped native SQLite bundle, not EF's InMemory provider.
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ArchiveOneDbContext>().UseSqlite(connection).Options;
        await using var context = new ArchiveOneDbContext(options);
        await context.Database.EnsureCreatedAsync();
        var id = Guid.NewGuid();
        var timestamp = DateTime.UtcNow;
        context.TrackRecords.Add(new TrackRecord
        {
            Id = id, FilePath = "track.wav", FileName = "track.wav", FileExtension = ".wav",
            FileSizeBytes = 2352, Title = "Archive track", Artist = "Artist", Album = "Album",
            TrackNumber = 1, CreatedAt = timestamp, LastModified = timestamp
        });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var restored = await context.TrackRecords.AsNoTracking().SingleAsync(t => t.Id == id);
        restored.Title.Should().Be("Archive track");
        restored.FileSizeBytes.Should().Be(2352);
        restored.CreatedAt.Should().Be(timestamp);
    }
}
