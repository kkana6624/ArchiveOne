using FluentAssertions;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Common;

namespace ArchiveOne.Tests.Domain.Entities;

public sealed class DiscTests
{
    [Fact]
    public void Create_ShouldSucceed_WithValidTracks()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500 },      // 100 seconds
            new() { Number = 2, StartFrame = 7500, EndFrame = 15000 }    // 100 seconds
        };

        // Act
        var result = Disc.Create(tracks);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Tracks.Should().HaveCount(2);
        result.Value.Tracks.Should().BeEquivalentTo(tracks);
    }

    [Fact]
    public void Create_ShouldFail_WithEmptyTrackList()
    {
        // Arrange
        var tracks = new List<Track>();

        // Act
        var result = Disc.Create(tracks);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidDisc);
        result.Error.Value.Message.Should().Contain("at least one track");
    }

    [Fact]
    public void Create_ShouldFail_WithNullTrackList()
    {
        // Arrange
        IEnumerable<Track>? tracks = null;

        // Act
        var result = Disc.Create(tracks!);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidDisc);
    }

    [Fact]
    public void TotalDuration_ShouldSumAllTrackDurations()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500 },      // 100 seconds
            new() { Number = 2, StartFrame = 7500, EndFrame = 15000 },   // 100 seconds
            new() { Number = 3, StartFrame = 15000, EndFrame = 18750 }   // 50 seconds
        };

        // Act
        var result = Disc.Create(tracks);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.TotalDuration.Should().BeCloseTo(
            TimeSpan.FromSeconds(250), 
            TimeSpan.FromMilliseconds(10)
        );
    }

    [Fact]
    public void Disc_ShouldBeImmutable()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500 }
        };
        var result = Disc.Create(tracks);
        var original = result.Value;

        // Act
        var modified = original with { Barcode = "1234567890123" };

        // Assert
        original.Barcode.Should().BeNull();
        modified.Barcode.Should().Be("1234567890123");
        modified.Tracks.Should().BeEquivalentTo(original.Tracks);
    }

    [Fact]
    public void Create_ShouldSetBarcodeIfProvided()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500 }
        };
        const string expectedBarcode = "1234567890123";

        // Act
        var result = Disc.Create(tracks, expectedBarcode);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Barcode.Should().Be(expectedBarcode);
    }

    [Fact]
    public void Tracks_ShouldBeReadOnly()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500 }
        };
        var result = Disc.Create(tracks);
        var disc = result.Value;

        // Act & Assert
        disc.Tracks.Should().BeAssignableTo<IReadOnlyList<Track>>();
    }

    [Fact]
    public void Create_ShouldAcceptMixedAudioAndDataTracks()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 7500, EndFrame = 15000, Type = TrackType.Data }
        };

        // Act
        var result = Disc.Create(tracks);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Tracks.Should().HaveCount(2);
        result.Value.Tracks[0].IsAudioTrack.Should().BeTrue();
        result.Value.Tracks[1].IsDataTrack.Should().BeTrue();
    }

    [Fact]
    public void TotalDuration_ShouldIncludeOnlyAudioTracks()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500, Type = TrackType.Audio },      // 100s
            new() { Number = 2, StartFrame = 7500, EndFrame = 15000, Type = TrackType.Data },   // 100s (ignored)
            new() { Number = 3, StartFrame = 15000, EndFrame = 18750, Type = TrackType.Audio }  // 50s
        };

        // Act
        var result = Disc.Create(tracks);

        // Assert
        result.IsSuccess.Should().BeTrue();
        // Only audio tracks (100 + 50 = 150 seconds)
        result.Value.TotalDuration.Should().BeCloseTo(
            TimeSpan.FromSeconds(150),
            TimeSpan.FromMilliseconds(10)
        );
    }

    [Fact]
    public void Create_ShouldDefaultAudioLeadOutToLastAudioTrackEnd_WhenNotGiven()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 7500, EndFrame = 15000, Type = TrackType.Audio },
            new() { Number = 3, StartFrame = 26400, EndFrame = 40000, Type = TrackType.Data }
        };

        // Act
        var result = Disc.Create(tracks);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.AudioLeadOutFrame.Should().Be(15000);
        result.Value.HasDataTracks.Should().BeTrue();
    }

    [Fact]
    public void Create_ShouldUseGivenAudioLeadOut_WhenItIsAfterLastAudioTrackStart()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 7500, EndFrame = 15000, Type = TrackType.Audio }
        };

        // Act
        var result = Disc.Create(tracks, audioLeadOutFrame: 14000);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.AudioLeadOutFrame.Should().Be(14000);
        result.Value.HasDataTracks.Should().BeFalse();
    }

    [Theory]
    [InlineData(7500)]
    [InlineData(100)]
    public void Create_ShouldFail_WhenAudioLeadOutIsNotAfterLastAudioTrackStart(int audioLeadOutFrame)
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 7500, EndFrame = 15000, Type = TrackType.Audio }
        };

        // Act
        var result = Disc.Create(tracks, audioLeadOutFrame: audioLeadOutFrame);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidDisc);
    }

    [Fact]
    public void Create_ShouldFail_WhenDiscHasNoAudioTracks()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 7500, Type = TrackType.Data }
        };

        // Act
        var result = Disc.Create(tracks);

        // Assert: a data-only disc cannot be ripped (and has no MusicBrainz Disc ID)
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.NoAudioTracks);
    }

    [Fact]
    public void HasDataTracks_ShouldBeFalse_WhenDiscIsDefault()
    {
        // Arrange
        var disc = default(Disc);

        // Act
        bool hasDataTracks = disc.HasDataTracks;

        // Assert
        hasDataTracks.Should().BeFalse();
    }
}
