using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Metadata;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests that TagLibWriter stores MusicBrainz identifiers and release fields under
/// the MusicBrainz Picard tag mapping, and still reads files written with the
/// older ArchiveOne keys.
/// </summary>
public class TagLibWriterPicardKeyTests : IDisposable
{
    private const string MusicBrainzUfidOwner = "http://musicbrainz.org";

    /// <summary>The keys ArchiveOne wrote before it adopted the Picard mapping.</summary>
    private static readonly string[] LegacyId3Keys =
        ["MUSICBRAINZ_RECORDINGID", "MUSICBRAINZ_RELEASEID", "MUSICBRAINZ_ARTISTID", "ISRC", "LABEL"];

    private static readonly string[] LegacyVorbisKeys = ["MUSICBRAINZ_RECORDINGID", "MUSICBRAINZ_RELEASEID"];

    private readonly TempDirectory _tempDirectory = new();
    private readonly TagLibWriter _writer = new(NullLogger<TagLibWriter>.Instance);

    public void Dispose() => _tempDirectory.Dispose();

    private static TrackMetadata CreateIdentifiedMetadata() => TagTestFiles.CreateSampleMetadata() with
    {
        MusicBrainzRecordingId = "rec-abc-123",
        MusicBrainzReleaseId = "release-xyz-789",
        MusicBrainzArtistId = "artist-b10bbbfc",
        Isrc = "GBAYE0601680",
        Barcode = "5099969945250",
        CatalogNumber = "PCS 7088",
        Label = "Apple Records"
    };

    /// <summary>Writes values under the old ArchiveOne keys, as earlier versions did.</summary>
    private static void WriteLegacyKeys(string path, Guid archiveOneId, string suffix = "")
    {
        var values = new Dictionary<string, string>
        {
            ["ARCHIVEONE_UUID"] = archiveOneId.ToString(),
            ["MUSICBRAINZ_RECORDINGID"] = "old-rec" + suffix,
            ["MUSICBRAINZ_RELEASEID"] = "old-release" + suffix,
            ["MUSICBRAINZ_ARTISTID"] = "old-artist" + suffix,
            ["ISRC"] = "OLDISRC" + suffix,
            ["BARCODE"] = "old-barcode" + suffix,
            ["CATALOGNUMBER"] = "old-catalog" + suffix,
            ["LABEL"] = "old-label" + suffix
        };
        using var file = TagLib.File.Create(path);
        if (file is TagLib.Flac.File)
        {
            var xiph = (TagLib.Ogg.XiphComment)file.GetTag(TagLib.TagTypes.Xiph, true);
            foreach (var (key, value) in values) xiph.SetField(key, value);
        }
        else
        {
            var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
            foreach (var (key, value) in values)
                TagLib.Id3v2.UserTextInformationFrame.Get(id3, key, true).Text = [value];
        }
        file.Save();
    }

    private static string? UserText(TagLib.Id3v2.Tag id3, string description) =>
        TagLib.Id3v2.UserTextInformationFrame.Get(id3, description, false)?.Text.FirstOrDefault();

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".wav")]
    public void WriteMetadata_ShouldUsePicardId3Frames(string extension)
    {
        // Arrange
        var path = TagTestFiles.CreateEmptyAudioFile(_tempDirectory.Path, extension);

        // Act
        var result = _writer.WriteMetadata(path, CreateIdentifiedMetadata());

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        using var file = TagLib.File.Create(path);
        var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, false);
        id3.Should().NotBeNull();
        TagLib.Id3v2.UniqueFileIdentifierFrame.Get(id3, MusicBrainzUfidOwner, false)!
            .Identifier.ToString(TagLib.StringType.Latin1).Should().Be("rec-abc-123");
        UserText(id3, "MusicBrainz Album Id").Should().Be("release-xyz-789");
        UserText(id3, "MusicBrainz Artist Id").Should().Be("artist-b10bbbfc");
        id3.GetTextAsString("TSRC").Should().Be("GBAYE0601680");
        id3.GetTextAsString("TPUB").Should().Be("Apple Records");
        UserText(id3, "CATALOGNUMBER").Should().Be("PCS 7088");
        UserText(id3, "BARCODE").Should().Be("5099969945250");
        UserText(id3, "ARCHIVEONE_UUID").Should().NotBeNullOrEmpty();
        LegacyId3Keys.Should().AllSatisfy(key => UserText(id3, key).Should().BeNull(key));
    }

    [Fact]
    public void WriteMetadata_ShouldUsePicardVorbisFields_ForFlac()
    {
        // Arrange
        var path = TagTestFiles.CreateEmptyFlacFile(_tempDirectory.Path);

        // Act
        var result = _writer.WriteMetadata(path, CreateIdentifiedMetadata());

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        using var file = TagLib.File.Create(path);
        var xiph = (TagLib.Ogg.XiphComment)file.GetTag(TagLib.TagTypes.Xiph, false);
        xiph.Should().NotBeNull();
        xiph.GetFirstField("MUSICBRAINZ_TRACKID").Should().Be("rec-abc-123");
        xiph.GetFirstField("MUSICBRAINZ_ALBUMID").Should().Be("release-xyz-789");
        xiph.GetFirstField("MUSICBRAINZ_ARTISTID").Should().Be("artist-b10bbbfc");
        xiph.GetFirstField("ISRC").Should().Be("GBAYE0601680");
        xiph.GetFirstField("LABEL").Should().Be("Apple Records");
        xiph.GetFirstField("CATALOGNUMBER").Should().Be("PCS 7088");
        xiph.GetFirstField("BARCODE").Should().Be("5099969945250");
        xiph.GetFirstField("ARCHIVEONE_UUID").Should().NotBeNullOrEmpty();
        LegacyVorbisKeys.Should().AllSatisfy(key => xiph.GetFirstField(key).Should().BeNull(key));
    }

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    [InlineData(".wav")]
    public void ReadMetadata_ShouldFallBackToLegacyKeys(string extension)
    {
        // Arrange
        var path = TagTestFiles.CreateEmptyAudioFile(_tempDirectory.Path, extension);
        var uuid = Guid.NewGuid();
        WriteLegacyKeys(path, uuid);

        // Act
        var result = _writer.ReadMetadata(path);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        var read = result.Value;
        read.ArchiveOneId.Should().Be(uuid);
        read.MusicBrainzRecordingId.Should().Be("old-rec");
        read.MusicBrainzReleaseId.Should().Be("old-release");
        read.MusicBrainzArtistId.Should().Be("old-artist");
        read.Isrc.Should().Be("OLDISRC");
        read.Barcode.Should().Be("old-barcode");
        read.CatalogNumber.Should().Be("old-catalog");
        read.Label.Should().Be("old-label");
    }

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    [InlineData(".wav")]
    public void WriteMetadata_ShouldReplaceLegacyKeysWithTheNewValues(string extension)
    {
        // Arrange
        var path = TagTestFiles.CreateEmptyAudioFile(_tempDirectory.Path, extension);
        WriteLegacyKeys(path, Guid.NewGuid());
        var metadata = CreateIdentifiedMetadata();

        // Act
        var result = _writer.WriteMetadata(path, metadata);

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        AssertNoLegacyKeys(path);
        var read = _writer.ReadMetadata(path).Value;
        read.ArchiveOneId.Should().Be(metadata.ArchiveOneId);
        read.MusicBrainzRecordingId.Should().Be("rec-abc-123");
        read.MusicBrainzReleaseId.Should().Be("release-xyz-789");
        read.MusicBrainzArtistId.Should().Be("artist-b10bbbfc");
        read.Isrc.Should().Be("GBAYE0601680");
        read.Label.Should().Be("Apple Records");
    }

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    [InlineData(".wav")]
    public void WriteMetadata_ShouldMoveLegacyValuesToStandardKeys_WhenNoNewValueIsGiven(string extension)
    {
        // Arrange: a null field leaves the existing value, which moves to the standard key
        var path = TagTestFiles.CreateEmptyAudioFile(_tempDirectory.Path, extension);
        WriteLegacyKeys(path, Guid.NewGuid());

        // Act
        var result = _writer.WriteMetadata(path, TagTestFiles.CreateSampleMetadata());

        // Assert
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        AssertNoLegacyKeys(path);
        var read = _writer.ReadMetadata(path).Value;
        read.MusicBrainzRecordingId.Should().Be("old-rec");
        read.MusicBrainzReleaseId.Should().Be("old-release");
        read.MusicBrainzArtistId.Should().Be("old-artist");
        read.Isrc.Should().Be("OLDISRC");
        read.Label.Should().Be("old-label");
    }

    [Theory]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    [InlineData(".wav")]
    public void ReadMetadata_ShouldPreferStandardKeysOverLegacyKeys(string extension)
    {
        // Arrange: standard keys first, then legacy keys added by an old writer
        var path = TagTestFiles.CreateEmptyAudioFile(_tempDirectory.Path, extension);
        var metadata = CreateIdentifiedMetadata();
        _writer.WriteMetadata(path, metadata).IsSuccess.Should().BeTrue();
        WriteLegacyKeys(path, metadata.ArchiveOneId, suffix: "-legacy");

        // Act
        var read = _writer.ReadMetadata(path).Value;

        // Assert
        read.MusicBrainzRecordingId.Should().Be("rec-abc-123");
        read.MusicBrainzReleaseId.Should().Be("release-xyz-789");
        if (extension == ".flac") return; // The other Vorbis keys did not change.
        read.MusicBrainzArtistId.Should().Be("artist-b10bbbfc");
        read.Isrc.Should().Be("GBAYE0601680");
        read.Label.Should().Be("Apple Records");
    }

    private static void AssertNoLegacyKeys(string path)
    {
        using var file = TagLib.File.Create(path);
        if (file.GetTag(TagLib.TagTypes.Id3v2, false) is TagLib.Id3v2.Tag id3)
            LegacyId3Keys.Should().AllSatisfy(key => UserText(id3, key).Should().BeNull(key));
        if (file.GetTag(TagLib.TagTypes.Xiph, false) is TagLib.Ogg.XiphComment xiph)
            LegacyVorbisKeys.Should().AllSatisfy(key => xiph.GetFirstField(key).Should().BeNull(key));
    }
}
