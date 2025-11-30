using System.IO;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Metadata;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests for TagLibWriter tag read/write functionality.
/// Uses actual audio files to test TagLib# integration.
/// </summary>
public class TagLibWriterBasicTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly ILogger<TagLibWriter> _logger;

    public TagLibWriterBasicTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"ArchiveOne_Test_{Guid.NewGuid()}");
        Directory.CreateDirectory(_tempDirectory);
        _logger = Substitute.For<ILogger<TagLibWriter>>();
    }

    [Fact]
    public void WriteMetadata_ShouldWriteBasicTags_ToMp3()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var metadata = CreateSampleMetadata();

        // Act
        var writeResult = writer.WriteMetadata(mp3Path, metadata);

        // Assert
        writeResult.IsSuccess.Should().BeTrue();

        // Verify by reading back
        var readResult = writer.ReadMetadata(mp3Path);
        readResult.IsSuccess.Should().BeTrue();
        readResult.Value.Title.Should().Be("Come Together");
        readResult.Value.Artist.Should().Be("The Beatles");
        readResult.Value.Album.Should().Be("Abbey Road");
    }

    [Fact]
    public void WriteMetadata_ShouldWriteTrackNumber()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var metadata = CreateSampleMetadata();

        // Act
        writer.WriteMetadata(mp3Path, metadata);

        // Assert
        var readResult = writer.ReadMetadata(mp3Path);
        readResult.Value.TrackNumber.Should().Be(1);
    }

    [Fact]
    public void WriteMetadata_ShouldWriteYear()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var metadata = CreateSampleMetadata();

        // Act
        writer.WriteMetadata(mp3Path, metadata);

        // Assert
        var readResult = writer.ReadMetadata(mp3Path);
        readResult.Value.Year.Should().Be(1969);
    }

    [Fact]
    public void WriteMetadata_ShouldWriteAlbumArtist()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var metadata = CreateSampleMetadata();

        // Act
        writer.WriteMetadata(mp3Path, metadata);

        // Assert
        var readResult = writer.ReadMetadata(mp3Path);
        readResult.Value.AlbumArtist.Should().Be("The Beatles");
    }

    [Fact]
    public void WriteMetadata_ShouldWriteTotalTracks()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var metadata = CreateSampleMetadata();

        // Act
        writer.WriteMetadata(mp3Path, metadata);

        // Assert
        var readResult = writer.ReadMetadata(mp3Path);
        readResult.Value.TotalTracks.Should().Be(17);
    }

    [Fact]
    public void WriteMetadata_ShouldHandleNullOptionalFields()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var metadata = new TrackMetadata
        {
            Title = "Test Track",
            Artist = "Test Artist",
            Album = "Test Album",
            TrackNumber = 1,
            ArchiveOneId = Guid.NewGuid(),
            // All optional fields are null
            AlbumArtist = null,
            Year = null,
            Genre = null,
            TotalTracks = null
        };

        // Act
        var result = writer.WriteMetadata(mp3Path, metadata);

        // Assert
        result.IsSuccess.Should().BeTrue();

        var readResult = writer.ReadMetadata(mp3Path);
        readResult.IsSuccess.Should().BeTrue();
        readResult.Value.Title.Should().Be("Test Track");
    }

    [Fact]
    public void ReadMetadata_ShouldReadExistingTags()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var metadata = CreateSampleMetadata();

        // Pre-populate with metadata
        writer.WriteMetadata(mp3Path, metadata);

        // Act
        var result = writer.ReadMetadata(mp3Path);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Title.Should().Be("Come Together");
        result.Value.Artist.Should().Be("The Beatles");
        result.Value.Album.Should().Be("Abbey Road");
        result.Value.TrackNumber.Should().Be(1);
        result.Value.Year.Should().Be(1969);
    }

    [Fact]
    public void WriteMetadata_ShouldOverwriteExistingTags()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = CreateEmptyMp3File();
        var originalMetadata = CreateSampleMetadata();
        var newMetadata = new TrackMetadata
        {
            Title = "Something",
            Artist = "The Beatles",
            Album = "Abbey Road",
            TrackNumber = 2,
            Year = 1969,
            ArchiveOneId = Guid.NewGuid()
        };

        // Act
        writer.WriteMetadata(mp3Path, originalMetadata);
        writer.WriteMetadata(mp3Path, newMetadata);

        // Assert
        var result = writer.ReadMetadata(mp3Path);
        result.Value.Title.Should().Be("Something");
        result.Value.TrackNumber.Should().Be(2);
    }

    [Fact]
    public void WriteMetadata_ShouldReturnError_ForCorruptedFile()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var corruptedPath = Path.Combine(_tempDirectory, "corrupted.mp3");
        File.WriteAllText(corruptedPath, "This is not an MP3 file");
        var metadata = CreateSampleMetadata();

        // Act
        var result = writer.WriteMetadata(corruptedPath, metadata);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.TagWriteError);
    }

    [Fact]
    public void ReadMetadata_ShouldReturnError_ForCorruptedFile()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var corruptedPath = Path.Combine(_tempDirectory, "corrupted.mp3");
        File.WriteAllText(corruptedPath, "This is not an MP3 file");

        // Act
        var result = writer.ReadMetadata(corruptedPath);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.TagReadError);
    }

    // Helper methods
    private TrackMetadata CreateSampleMetadata()
    {
        return new TrackMetadata
        {
            Title = "Come Together",
            Artist = "The Beatles",
            Album = "Abbey Road",
            AlbumArtist = "The Beatles",
            TrackNumber = 1,
            TotalTracks = 17,
            Year = 1969,
            Genre = "Rock",
            ArchiveOneId = Guid.NewGuid()
        };
    }

    private string CreateEmptyMp3File()
    {
        var fileName = $"test_{Guid.NewGuid()}.mp3";
        var filePath = Path.Combine(_tempDirectory, fileName);

        // Create a minimal valid MP3 file
        // ID3v2 header + minimal frame + audio data
        var mp3Data = new byte[]
        {
            // ID3v2.4 header
            0x49, 0x44, 0x33, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            // Minimal MP3 frame header (MPEG 1 Layer 3, 128 kbps, 44.1 kHz)
            0xFF, 0xFB, 0x90, 0x00,
            // Padding to make it valid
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
