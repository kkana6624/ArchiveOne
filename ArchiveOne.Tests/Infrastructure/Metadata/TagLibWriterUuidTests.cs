using System.IO;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Domain.Common;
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
        var mp3Path = TagTestFiles.CreateEmptyMp3File(_tempDirectory);
        var expectedUuid = Guid.NewGuid();
        var metadata = TagTestFiles.CreateSampleMetadata() with { ArchiveOneId = expectedUuid };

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
        var mp3Path = TagTestFiles.CreateEmptyMp3File(_tempDirectory);
        var metadata = TagTestFiles.CreateSampleMetadata() with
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
        var mp3Path = TagTestFiles.CreateEmptyMp3File(_tempDirectory);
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
    public void ReadMetadata_ShouldFailWithNoArchiveOneId_WhenUuidIsMissing()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = TagTestFiles.CreateEmptyMp3File(_tempDirectory);
        
        // Write file WITHOUT custom tags (only standard tags)
        using (var file = TagLib.File.Create(mp3Path))
        {
            file.Tag.Title = "Test Track";
            file.Save();
        }

        // Act
        var result = writer.ReadMetadata(mp3Path);

        // Assert
        result.IsFailure.Should().BeTrue("a file without an ArchiveOne UUID is not an ArchiveOne rip");
        result.Error!.Value.Code.Should().Be(ErrorCodes.NoArchiveOneId);
    }

    [Fact]
    public void ReadMetadata_ShouldFailWithNoArchiveOneId_WhenUuidIsNotAGuid()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = TagTestFiles.CreateEmptyMp3File(_tempDirectory);
        using (var file = TagLib.File.Create(mp3Path))
        {
            var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
            TagLib.Id3v2.UserTextInformationFrame.Get(id3, "ARCHIVEONE_UUID", true).Text = ["not-a-guid"];
            file.Save();
        }

        // Act
        var result = writer.ReadMetadata(mp3Path);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.NoArchiveOneId);
    }

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    public void WriteMetadata_ShouldRoundTripReleaseIdentifiers(string extension)
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var path = extension == ".mp3"
            ? TagTestFiles.CreateEmptyMp3File(_tempDirectory)
            : TagTestFiles.CreateEmptyFlacFile(_tempDirectory);
        var expectedUuid = Guid.NewGuid();
        var metadata = TagTestFiles.CreateSampleMetadata() with
        {
            ArchiveOneId = expectedUuid,
            MusicBrainzRecordingId = "rec-abc-123",
            MusicBrainzReleaseId = "release-xyz-789",
            MusicBrainzArtistId = "artist-b10bbbfc",
            Isrc = "GBAYE0601680",
            Barcode = "5099969945250",
            CatalogNumber = "PCS 7088",
            Label = "Apple Records"
        };

        // Act
        var writeResult = writer.WriteMetadata(path, metadata);

        // Assert
        writeResult.IsSuccess.Should().BeTrue(writeResult.Error?.Message);
        var readResult = writer.ReadMetadata(path);
        readResult.IsSuccess.Should().BeTrue(readResult.Error?.Message);
        var read = readResult.Value;
        read.Title.Should().Be("Come Together");
        read.Artist.Should().Be("The Beatles");
        read.Album.Should().Be("Abbey Road");
        read.TrackNumber.Should().Be(1);
        read.ArchiveOneId.Should().Be(expectedUuid);
        read.MusicBrainzRecordingId.Should().Be("rec-abc-123");
        read.MusicBrainzReleaseId.Should().Be("release-xyz-789");
        read.MusicBrainzArtistId.Should().Be("artist-b10bbbfc");
        read.Isrc.Should().Be("GBAYE0601680");
        read.Barcode.Should().Be("5099969945250");
        read.CatalogNumber.Should().Be("PCS 7088");
        read.Label.Should().Be("Apple Records");
    }

    [Fact]
    public void WriteMetadata_ShouldPreserveStandardTagsWithCustomTags()
    {
        // Arrange
        var writer = new TagLibWriter(_logger);
        var mp3Path = TagTestFiles.CreateEmptyMp3File(_tempDirectory);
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

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, true);
        }
    }
}
