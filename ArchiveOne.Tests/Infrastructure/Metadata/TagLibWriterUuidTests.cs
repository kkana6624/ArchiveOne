using System.IO;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Metadata;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests for TagLibWriter custom tag functionality (UUID Anchor System).
/// Tests ArchiveOne UUID and MusicBrainz IDs embedding.
/// </summary>
public class TagLibWriterUuidTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly ILogger<TagLibWriter> _logger;

    public TagLibWriterUuidTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"ArchiveOne_Test_{Guid.NewGuid()}");
        Directory.CreateDirectory(_tempDirectory);
        _logger = Substitute.For<ILogger<TagLibWriter>>();
    }

    [Fact]
    public void WriteMetadata_ShouldEmbedArchiveOneUuid()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var expectedUuid = Guid.NewGuid();
        var metadata = CreateSampleMetadata() with { ArchiveOneId = expectedUuid };

        // Act
        var writeResult = writer.WriteMetadata(mp3Path, metadata);

        // Assert
        writeResult.IsSuccess.Should().BeTrue();

        var readResult = writer.ReadMetadata(mp3Path);
        readResult.IsSuccess.Should().BeTrue();
        readResult.Value.ArchiveOneId.Should().Be(expectedUuid);
    }

    [Fact]
    public void WriteMetadata_ShouldEmbedMusicBrainzRecordingId()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var metadata = CreateSampleMetadata() with
        {
            MusicBrainzRecordingId = "rec-123-456-789"
        };

        // Act
        writer.WriteMetadata(mp3Path, metadata);

        // Assert
        var readResult = writer.ReadMetadata(mp3Path);
        readResult.Value.MusicBrainzRecordingId.Should().Be("rec-123-456-789");
    }

    [Fact]
    public void WriteMetadata_ShouldEmbedAllCustomTags()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var expectedUuid = Guid.NewGuid();
        var metadata = new TrackMetadata
        {
            Title = "Come Together",
            Artist = "The Beatles",
            Album = "Abbey Road",
            TrackNumber = 1,
            ArchiveOneId = expectedUuid,
            MusicBrainzRecordingId = "rec-abc-123",
            MusicBrainzReleaseId = "release-xyz-789",
            Isrc = "GBAYE0601680"
        };

        // Act
        writer.WriteMetadata(mp3Path, metadata);

        // Assert
        var readResult = writer.ReadMetadata(mp3Path);
        readResult.Value.ArchiveOneId.Should().Be(expectedUuid);
        readResult.Value.MusicBrainzRecordingId.Should().Be("rec-abc-123");
        readResult.Value.MusicBrainzReleaseId.Should().Be("release-xyz-789");
        readResult.Value.Isrc.Should().Be("GBAYE0601680");
    }

    [Fact]
    public void ReadMetadata_ShouldHandleMissingArchiveOneUuid()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        
        // Write file WITHOUT custom tags (only standard tags)
        using (var file = TagLib.File.Create(mp3Path))
        {
            file.Tag.Title = "Test Track";
            file.Save();
        }

        // Act
        var result = writer.ReadMetadata(mp3Path);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.ArchiveOneId.Should().Be(Guid.Empty, 
            "Missing ArchiveOneId should return Guid.Empty");
        result.Value.Title.Should().Be("Test Track");
    }

    [Fact]
    public void WriteMetadata_ShouldPreserveStandardTagsWithCustomTags()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var expectedUuid = Guid.NewGuid();
        var metadata = new TrackMetadata
        {
            Title = "Come Together",
            Artist = "The Beatles",
            Album = "Abbey Road",
            TrackNumber = 1,
            Year = 1969,
            ArchiveOneId = expectedUuid,
            MusicBrainzRecordingId = "rec-123"
        };

        // Act
        writer.WriteMetadata(mp3Path, metadata);

        // Assert
        var readResult = writer.ReadMetadata(mp3Path);
        
        // Verify standard tags are preserved
        readResult.Value.Title.Should().Be("Come Together");
        readResult.Value.Artist.Should().Be("The Beatles");
        readResult.Value.Year.Should().Be(1969);
        
        // Verify custom tags are embedded
        readResult.Value.ArchiveOneId.Should().Be(expectedUuid);
        readResult.Value.MusicBrainzRecordingId.Should().Be("rec-123");
    }

    // Helper methods
    private TrackMetadata CreateSampleMetadata()
    {
        return new TrackMetadata
        {
            Title = "Come Together",
            Artist = "The Beatles",
            Album = "Abbey Road",
            TrackNumber = 1,
            ArchiveOneId = Guid.NewGuid()
        };
    }

    private string CreateEmptyMp3File()
    {
        var fileName = $"test_{Guid.NewGuid()}.mp3";
        var filePath = Path.Combine(_tempDirectory, fileName);

        // Create a minimal valid MP3 file
        var mp3Data = new byte[]
        {
            // ID3v2.4 header
            0x49, 0x44, 0x33, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            // Minimal MP3 frame header
            0xFF, 0xFB, 0x90, 0x00,
            // Padding
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
        };

        File.WriteAllBytes(filePath, mp3Data);
        return filePath;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, true);
        }
    }
}
