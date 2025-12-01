using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Tagging;

namespace ArchiveOne.Tests.Infrastructure.Tagging;

/// <summary>
/// Tests for TagLibTagWriter.
/// </summary>
public sealed class TagLibTagWriterTests : IDisposable
{
    private readonly ILogger<TagLibTagWriter> _logger;
    private readonly TagLibTagWriter _tagWriter;
    private readonly string _testDirectory;

    public TagLibTagWriterTests()
    {
        _logger = Substitute.For<ILogger<TagLibTagWriter>>();
        _tagWriter = new TagLibTagWriter(_logger);
        _testDirectory = Path.Combine(Path.GetTempPath(), $"ArchiveOne_TagTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDirectory);
    }

    [Fact]
    public void SupportedExtensions_ShouldIncludeCommonFormats()
    {
        // Assert
        _tagWriter.SupportedExtensions.Should().Contain(".mp3");
        _tagWriter.SupportedExtensions.Should().Contain(".flac");
        _tagWriter.SupportedExtensions.Should().Contain(".wav");
    }

    [Fact]
    public void WriteMetadata_ShouldReturnFailure_WhenFilePathIsEmpty()
    {
        // Arrange
        var metadata = CreateSampleMetadata();

        // Act
        var result = _tagWriter.WriteMetadata(string.Empty, metadata);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Message.Should().Contain("cannot be null or empty");
    }

    [Fact]
    public void WriteMetadata_ShouldReturnFailure_WhenFileDoesNotExist()
    {
        // Arrange
        var metadata = CreateSampleMetadata();
        var nonExistentPath = Path.Combine(_testDirectory, "nonexistent.mp3");

        // Act
        var result = _tagWriter.WriteMetadata(nonExistentPath, metadata);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Message.Should().Contain("not found");
    }

    [Fact]
    public void ReadMetadata_ShouldReturnFailure_WhenFilePathIsEmpty()
    {
        // Act
        var result = _tagWriter.ReadMetadata(string.Empty);

        // Assert
        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void ReadMetadata_ShouldReturnFailure_WhenFileDoesNotExist()
    {
        // Arrange
        var nonExistentPath = Path.Combine(_testDirectory, "nonexistent.flac");

        // Act
        var result = _tagWriter.ReadMetadata(nonExistentPath);

        // Assert
        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void WriteMetadata_ShouldHandleUnsupportedFormat()
    {
        // Arrange
        var metadata = CreateSampleMetadata();
        var testFile = Path.Combine(_testDirectory, "test.txt");
        File.WriteAllText(testFile, "Not an audio file");

        // Act
        var result = _tagWriter.WriteMetadata(testFile, metadata);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be("UNSUPPORTED_FORMAT");
    }

    // Note: Full integration tests with actual audio files would require
    // sample audio files in the test resources. These are basic unit tests
    // to verify the error handling logic.

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testDirectory))
            {
                Directory.Delete(_testDirectory, true);
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    private static TrackMetadata CreateSampleMetadata()
    {
        return new TrackMetadata
        {
            Title = "Test Track",
            Artist = "Test Artist",
            Album = "Test Album",
            AlbumArtist = "Test Album Artist",
            TrackNumber = 1,
            TotalTracks = 10,
            DiscNumber = 1,
            TotalDiscs = 1,
            Year = 2024,
            Genre = "Test Genre",
            Duration = TimeSpan.FromMinutes(3),
            ArchiveOneId = Guid.NewGuid(),
            MusicBrainzRecordingId = Guid.NewGuid().ToString(),
            MusicBrainzReleaseId = Guid.NewGuid().ToString(),
            Isrc = "USTEST1234567",
            Barcode = "1234567890123",
            CatalogNumber = "TEST001",
            Label = "Test Label",
            Comment = "Test comment"
        };
    }
}
