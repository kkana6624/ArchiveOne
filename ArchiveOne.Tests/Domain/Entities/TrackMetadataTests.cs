using ArchiveOne.Domain.Entities;
using FluentAssertions;

namespace ArchiveOne.Tests.Domain.Entities;

/// <summary>
/// Tests for the <see cref="TrackMetadata.FromRecording"/> factory, the single
/// place where a MusicBrainz Recording/Release pair becomes TrackMetadata.
/// </summary>
public class TrackMetadataTests
{
    [Fact]
    public void FromRecording_ShouldMapRecordingAndReleaseFields()
    {
        var recording = CreateRecording();
        var release = CreateRelease(recording);
        var id = Guid.NewGuid();

        var metadata = TrackMetadata.FromRecording(recording, release, id);

        metadata.Title.Should().Be("Come Together");
        metadata.Artist.Should().Be("The Beatles");
        metadata.Album.Should().Be("Abbey Road");
        metadata.AlbumArtist.Should().Be("The Beatles");
        metadata.TrackNumber.Should().Be(1);
        metadata.TotalTracks.Should().Be(1);
        metadata.DiscNumber.Should().Be(2);
        metadata.TotalDiscs.Should().Be(3);
        metadata.Year.Should().Be(1969);
        metadata.Duration.Should().Be(TimeSpan.FromSeconds(259));
        metadata.ArchiveOneId.Should().Be(id);
        metadata.MusicBrainzRecordingId.Should().Be("rec-1");
        metadata.MusicBrainzReleaseId.Should().Be("rel-1");
        metadata.Isrc.Should().Be("GBAYE0601690");
        metadata.Barcode.Should().Be("5099969945250");
        metadata.CatalogNumber.Should().Be("PCS 7088");
        metadata.Label.Should().Be("Apple Records");
    }

    [Fact]
    public void FromRecording_ShouldUseGivenTrackNumberAndTotalTracks()
    {
        var recording = CreateRecording();
        var release = CreateRelease(recording);

        var metadata = TrackMetadata.FromRecording(
            recording, release, Guid.NewGuid(), trackNumber: 7, totalTracks: 12);

        metadata.TrackNumber.Should().Be(7);
        metadata.TotalTracks.Should().Be(12);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void FromRecording_ShouldFallBackToReleaseArtist_WhenRecordingArtistIsBlank(string artist)
    {
        var recording = CreateRecording() with { Artist = artist };
        var release = CreateRelease(recording);

        var metadata = TrackMetadata.FromRecording(recording, release, Guid.NewGuid());

        metadata.Artist.Should().Be("The Beatles");
    }

    private static Recording CreateRecording() => new()
    {
        Id = "rec-1",
        Title = "Come Together",
        Artist = "The Beatles",
        Position = 1,
        Duration = TimeSpan.FromSeconds(259),
        Isrc = "GBAYE0601690",
        DiscNumber = 2
    };

    private static Release CreateRelease(Recording recording) => new()
    {
        Id = "rel-1",
        Title = "Abbey Road",
        Artist = "The Beatles",
        ReleaseDate = new DateTime(1969, 9, 26),
        Barcode = "5099969945250",
        CatalogNumber = "PCS 7088",
        Label = "Apple Records",
        TotalDiscs = 3,
        Recordings = new[] { recording }
    };
}
