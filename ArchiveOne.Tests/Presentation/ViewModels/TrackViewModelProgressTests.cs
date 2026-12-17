using FluentAssertions;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.ViewModels;

namespace ArchiveOne.Tests.Presentation.ViewModels;

public sealed class TrackViewModelProgressTests
{
    private readonly TrackViewModel _track = new(Track.Create(1, 0, 26).Value);

    [Fact]
    public void Progress_ShouldBeTheAverageOfRippingAndEveryEncoder()
    {
        _track.InitializeEncoderStatuses(["WAV", "FLAC"]);

        _track.UpdateRippingProgress(90);
        _track.UpdateEncoderProgress("WAV", 60);
        _track.UpdateEncoderProgress("FLAC", 30);

        _track.Progress.Should().Be(60);
    }

    [Fact]
    public void Progress_ShouldNeverGoBackwardsAndClampTo100()
    {
        _track.InitializeEncoderStatuses(["WAV"]);

        _track.UpdateRippingProgress(150);
        _track.UpdateEncoderProgress("WAV", 40);
        _track.UpdateEncoderProgress("WAV", 10);

        _track.Progress.Should().Be(70);
    }

    [Fact]
    public void Progress_ShouldIgnoreStagesThatWereNotInitialized()
    {
        _track.InitializeEncoderStatuses(["WAV"]);

        _track.UpdateEncoderProgress("MP3", 100);

        _track.Progress.Should().Be(0);
    }

    [Fact]
    public void Reset_ShouldDropTheStagesOfThePreviousAttempt()
    {
        _track.InitializeEncoderStatuses(["WAV"]);
        _track.UpdateRippingProgress(50);

        _track.Reset();
        _track.UpdateRippingProgress(50);

        _track.Progress.Should().Be(0);
    }

    [Fact]
    public void SetError_ShouldResetProgress()
    {
        _track.InitializeEncoderStatuses(["WAV"]);
        _track.UpdateRippingProgress(50);

        _track.SetError("boom");

        _track.Progress.Should().Be(0);
        _track.Status.Should().Contain("boom");
    }
}
