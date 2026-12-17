using FluentAssertions;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.ViewModels;

namespace ArchiveOne.Tests.Presentation.ViewModels;

public sealed class TrackMetadataViewModelTests
{
    private static readonly TrackMetadata Source = new()
    {
        Title = "Title", Artist = "Artist", Album = "Album", AlbumArtist = "Album Artist",
        TrackNumber = 3, TotalTracks = 12, Year = 1999, Genre = "Rock", Duration = TimeSpan.FromSeconds(200),
        ArchiveOneId = Guid.NewGuid(), MusicBrainzRecordingId = "rec", MusicBrainzReleaseId = "rel",
        Isrc = "JPXX00000001", Barcode = "4900000000000", Label = "Label", Comment = "Comment"
    };

    [Fact]
    public void ToTrackMetadata_ShouldReturnTheSourceUnchanged_WhenNothingWasEdited()
    {
        new TrackMetadataViewModel(Source).ToTrackMetadata().Should().Be(Source);
    }

    [Fact]
    public void ToTrackMetadata_ShouldApplyEditsAndKeepEveryOtherField()
    {
        var editor = new TrackMetadataViewModel(Source) { Title = "New title", Artist = "New artist", Album = "New album" };

        editor.ToTrackMetadata().Should().Be(Source with { Title = "New title", Artist = "New artist", Album = "New album" });
    }

    [Fact]
    public void ShouldExposeTrackNumberAndUuidOfTheSource()
    {
        var editor = new TrackMetadataViewModel(Source);

        editor.TrackNumber.Should().Be(3);
        editor.TrackNumberDisplay.Should().Be("03");
        editor.ArchiveOneId.Should().Be(Source.ArchiveOneId);
        editor.TitleAutomationId.Should().Be("EditTitle3");
    }
}
