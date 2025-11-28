using FluentAssertions;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

public sealed class TrackTypeTests
{
    [Fact]
    public void TrackType_ShouldHaveAudioValue()
    {
        // Arrange & Act
        var audioType = TrackType.Audio;

        // Assert
        audioType.Should().Be(TrackType.Audio);
        ((int)audioType).Should().Be(0);
    }

    [Fact]
    public void TrackType_ShouldHaveDataValue()
    {
        // Arrange & Act
        var dataType = TrackType.Data;

        // Assert
        dataType.Should().Be(TrackType.Data);
        ((int)dataType).Should().Be(1);
    }
}
