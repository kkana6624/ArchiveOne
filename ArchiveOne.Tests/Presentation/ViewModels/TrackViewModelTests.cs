using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Presentation.ViewModels;
using FluentAssertions;

namespace ArchiveOne.Tests.Presentation.ViewModels;

public sealed class TrackViewModelTests
{
    [Fact]
    public void CompletedTrackIgnoresLateProgressAndCanBeResetForANewAttempt()
    {
        var track = new TrackViewModel(Track.Create(1, 0, 26).Value);
        track.InitializeEncoderStatuses(["WAV"]);
        track.MarkCompleted();
        var completedStatus = track.Status;
        track.UpdateRippingProgress(50);
        track.UpdateEncoderProgress("WAV", 20);
        track.Status.Should().Be(completedStatus);
        track.Progress.Should().Be(100);
        track.Reset();
        track.IsCompleted.Should().BeFalse();
        track.Progress.Should().Be(0);
    }

    [Fact]
    public void ProgressIsTheAverageOfTheRippingAndEncoderStages()
    {
        var track = new TrackViewModel(Track.Create(1, 0, 26).Value);
        track.InitializeEncoderStatuses(["WAV", "FLAC"]);

        track.UpdateRippingProgress(90);
        track.UpdateEncoderProgress("WAV", 60);

        track.Progress.Should().Be(50);
        track.Status.Should().Be(UiText.Get("TrackProgress", 50.0));
    }

    [Fact]
    public void DisplayTextFallsBackUntilMetadataIsAssigned()
    {
        var track = new TrackViewModel(Track.Create(3, 0, 26).Value);
        track.DisplayTitle.Should().Be(UiText.Get("TrackTitle", 3));
        track.DisplayArtist.Should().Be(UiText.Get("UnknownArtist"));

        track.Metadata = new TrackMetadata
        {
            Title = "Song", Artist = "Singer", Album = "Album", TrackNumber = 3, ArchiveOneId = Guid.NewGuid()
        };

        track.DisplayTitle.Should().Be("Song");
        track.DisplayArtist.Should().Be("Singer");
    }
}
