using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

public sealed class TrackTests
{
    [Fact]
    public void Duration_ShouldCalculateCorrectly_For75Frames()
    {
        // Arrange - CD standard: 75 frames = 1 second
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 75
        };

        // Act
        var duration = track.Duration;

        // Assert
        duration.Should().Be(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Duration_ShouldCalculateCorrectly_ForMultipleSeconds()
    {
        // Arrange - 3 minutes = 180 seconds = 13500 frames
        var track = new Track
        {
            Number = 2,
            StartFrame = 150,
            EndFrame = 13650
        };

        // Act
        var duration = track.Duration;

        // Assert
        duration.Should().BeCloseTo(TimeSpan.FromMinutes(3), TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public void Duration_ShouldBeZero_WhenStartAndEndFramesAreEqual()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 100,
            EndFrame = 100
        };

        // Act
        var duration = track.Duration;

        // Assert
        duration.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Track_ShouldBeImmutable()
    {
        // Arrange
        var original = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000
        };

        // Act
        var modified = original with { Number = 2 };

        // Assert
        original.Number.Should().Be(1);
        modified.Number.Should().Be(2);
        modified.StartFrame.Should().Be(original.StartFrame);
        modified.EndFrame.Should().Be(original.EndFrame);
    }

    [Fact]
    public void FramesToTimeSpan_ShouldUseCorrectConversionRate()
    {
        // Arrange - Test the CD Red Book standard of 75 frames per second
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 750 // 10 seconds
        };

        // Act
        var duration = track.Duration;

        // Assert
        duration.TotalSeconds.Should().BeApproximately(10.0, 0.01);
    }

    [Fact]
    public void Track_ShouldDefaultToAudioType()
    {
        // Arrange & Act
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000
        };

        // Assert
        track.Type.Should().Be(TrackType.Audio);
    }

    [Fact]
    public void Track_ShouldIdentifyAudioTrack()
    {
        // Arrange
        var track = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000,
            Type = TrackType.Audio
        };

        // Act & Assert
        track.IsAudioTrack.Should().BeTrue();
        track.IsDataTrack.Should().BeFalse();
    }

    [Fact]
    public void Track_ShouldIdentifyDataTrack()
    {
        // Arrange
        var track = new Track
        {
            Number = 2,
            StartFrame = 1000,
            EndFrame = 2000,
            Type = TrackType.Data
        };

        // Act & Assert
        track.IsDataTrack.Should().BeTrue();
        track.IsAudioTrack.Should().BeFalse();
    }

    [Fact]
    public void Track_WithOperator_ShouldPreserveTypeWhenNotModified()
    {
        // Arrange
        var original = new Track
        {
            Number = 1,
            StartFrame = 0,
            EndFrame = 1000,
            Type = TrackType.Data
        };

        // Act
        var modified = original with { Number = 2 };

        // Assert
        modified.Type.Should().Be(TrackType.Data);
    }

    [Fact]
    public void Create_ShouldSucceed_WithValidValues()
    {
        // Act
        var result = Track.Create(3, 150, 7650, TrackType.Data);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Number.Should().Be(3);
        result.Value.StartFrame.Should().Be(150);
        result.Value.EndFrame.Should().Be(7650);
        result.Value.Type.Should().Be(TrackType.Data);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_ShouldFail_WhenNumberIsNotPositive(int number)
    {
        var result = Track.Create(number, 0, 75);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidTrack);
        result.Error.Value.Message.Should().Contain("number");
    }

    [Fact]
    public void Create_ShouldFail_WhenStartFrameIsNegative()
    {
        var result = Track.Create(1, -1, 75);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidTrack);
        result.Error.Value.Message.Should().Contain("Start frame");
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(100, 99)]
    public void Create_ShouldFail_WhenEndFrameIsNotAfterStartFrame(int startFrame, int endFrame)
    {
        var result = Track.Create(1, startFrame, endFrame);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidTrack);
        result.Error.Value.Message.Should().Contain("End frame");
    }
}
