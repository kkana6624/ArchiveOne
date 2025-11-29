using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Database;
using ArchiveOne.Infrastructure.Library;

namespace ArchiveOne.Tests.Infrastructure.Library;

/// <summary>
/// Tests for LibraryScanner.
/// </summary>
public sealed class LibraryScannerTests : IDisposable
{
    private readonly ArchiveOneDbContext _dbContext;
    private readonly ITagWriter _tagWriter;
    private readonly ILogger<LibraryScanner> _logger;
    private readonly LibraryScanner _scanner;

    public LibraryScannerTests()
    {
        // Create in-memory database
        var options = new DbContextOptionsBuilder<ArchiveOneDbContext>()
            .UseInMemoryDatabase($"TestDb_{Guid.NewGuid():N}")
            .Options;

        _dbContext = new ArchiveOneDbContext(options);
        _tagWriter = Substitute.For<ITagWriter>();
        _logger = Substitute.For<ILogger<LibraryScanner>>();
        _scanner = new LibraryScanner(_dbContext, _tagWriter, _logger);
    }

    [Fact]
    public async Task ScanDirectoryAsync_ShouldReturnFailure_WhenDirectoryPathIsEmpty()
    {
        // Act
        var result = await _scanner.ScanDirectoryAsync(string.Empty);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Message.Should().Contain("cannot be null or empty");
    }

    [Fact]
    public async Task ScanDirectoryAsync_ShouldReturnFailure_WhenDirectoryDoesNotExist()
    {
        // Arrange
        var nonExistentPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        // Act
        var result = await _scanner.ScanDirectoryAsync(nonExistentPath);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Message.Should().Contain("not found");
    }

    [Fact]
    public async Task FindByIdAsync_ShouldReturnTrack_WhenExists()
    {
        // Arrange
        var trackId = Guid.NewGuid();
        var track = CreateSampleTrackRecord(trackId);
        await _dbContext.TrackRecords.AddAsync(track);
        await _dbContext.SaveChangesAsync();

        // Act
        var result = await _scanner.FindByIdAsync(trackId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(trackId);
        result.Value.Title.Should().Be("Test Track");
    }

    [Fact]
    public async Task FindByIdAsync_ShouldReturnFailure_WhenNotExists()
    {
        // Arrange
        var nonExistentId = Guid.NewGuid();

        // Act
        var result = await _scanner.FindByIdAsync(nonExistentId);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be("TRACK_NOT_FOUND");
    }

    [Fact]
    public async Task FindByFilePathAsync_ShouldReturnTrack_WhenExists()
    {
        // Arrange
        var filePath = @"C:\Music\test.mp3";
        var track = CreateSampleTrackRecord(Guid.NewGuid(), filePath);
        await _dbContext.TrackRecords.AddAsync(track);
        await _dbContext.SaveChangesAsync();

        // Act
        var result = await _scanner.FindByFilePathAsync(filePath);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.FilePath.Should().Be(filePath);
    }

    [Fact]
    public async Task FindByFilePathAsync_ShouldReturnFailure_WhenNotExists()
    {
        // Arrange
        var nonExistentPath = @"C:\Music\nonexistent.mp3";

        // Act
        var result = await _scanner.FindByFilePathAsync(nonExistentPath);

        // Assert
        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task GetAllTracksAsync_ShouldReturnAllTracks()
    {
        // Arrange
        var track1 = CreateSampleTrackRecord(Guid.NewGuid(), @"C:\Music\track1.mp3");
        var track2 = CreateSampleTrackRecord(Guid.NewGuid(), @"C:\Music\track2.mp3");
        
        await _dbContext.TrackRecords.AddRangeAsync(track1, track2);
        await _dbContext.SaveChangesAsync();

        // Act
        var tracks = await _scanner.GetAllTracksAsync();

        // Assert
        tracks.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetAllTracksAsync_ShouldReturnEmpty_WhenNoTracks()
    {
        // Act
        var tracks = await _scanner.GetAllTracksAsync();

        // Assert
        tracks.Should().BeEmpty();
    }

    [Fact]
    public async Task FindByFilePathAsync_ShouldReturnFailure_WhenPathIsEmpty()
    {
        // Act
        var result = await _scanner.FindByFilePathAsync(string.Empty);

        // Assert
        result.IsFailure.Should().BeTrue();
    }

    public void Dispose()
    {
        _dbContext?.Dispose();
    }

    private static TrackRecord CreateSampleTrackRecord(Guid id, string? filePath = null)
    {
        var path = filePath ?? @"C:\Music\test.mp3";
        
        return new TrackRecord
        {
            Id = id,
            FilePath = path,
            FileName = Path.GetFileName(path),
            FileExtension = Path.GetExtension(path),
            FileSizeBytes = 1024 * 1024, // 1MB
            Title = "Test Track",
            Artist = "Test Artist",
            Album = "Test Album",
            TrackNumber = 1,
            CreatedAt = DateTime.UtcNow,
            LastModified = DateTime.UtcNow
        };
    }
}
