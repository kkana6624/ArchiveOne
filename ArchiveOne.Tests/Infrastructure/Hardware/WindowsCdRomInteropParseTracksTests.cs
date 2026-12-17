using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware;

namespace ArchiveOne.Tests.Infrastructure.Hardware;

/// <summary>
/// Tests for <see cref="WindowsCdRomInterop.ParseTracks"/>.
/// </summary>
public sealed class WindowsCdRomInteropParseTracksTests
{
    [Fact]
    public void ParseTracks_ShouldReturnTracksWithBoundaries_WhenTocIsValidAudioCd()
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddTrack(2, 15000)
            .AddTrack(3, 32000)
            .AddLeadOut(50000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(3);

        result.Value[0].Number.Should().Be(1);
        result.Value[0].StartFrame.Should().Be(0);
        result.Value[0].EndFrame.Should().Be(15000);

        result.Value[1].Number.Should().Be(2);
        result.Value[1].StartFrame.Should().Be(15000);
        result.Value[1].EndFrame.Should().Be(32000);

        result.Value[2].Number.Should().Be(3);
        result.Value[2].StartFrame.Should().Be(32000);
        result.Value[2].EndFrame.Should().Be(50000, "the last track ends at the lead-out");

        result.Value.Should().OnlyContain(t => t.Type == TrackType.Audio);
    }

    [Fact]
    public void ParseTracks_ShouldUseActualTrackNumbers_WhenFirstTrackIsNotOne()
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(5, 0)
            .AddTrack(6, 20000)
            .AddLeadOut(40000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Select(t => t.Number).Should().Equal(5, 6);
        result.Value[1].EndFrame.Should().Be(40000);
    }

    [Fact]
    public void ParseTracks_ShouldFail_WhenLeadOutIsMissing()
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddTrack(2, 15000)
            .AddTrack(3, 32000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadTocError);
        result.Error!.Value.Message.Should().Contain("track 3");
    }

    [Fact]
    public void ParseTracks_ShouldFail_WhenLeadOutIsBeforeLastTrackStart()
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddTrack(2, 15000)
            .AddLeadOut(10000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadTocError);
        result.Error!.Value.Message.Should().Contain("track 2");
    }

    [Fact]
    public void ParseTracks_ShouldFail_WhenNextTrackStartsBeforeCurrentTrack()
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(1, 20000)
            .AddTrack(2, 15000)
            .AddLeadOut(40000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadTocError);
        result.Error!.Value.Message.Should().Contain("track 1");
    }

    [Fact]
    public void ParseTracks_ShouldFail_WhenTrackHasZeroLength()
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddTrack(2, 15000)
            .AddLeadOut(15000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadTocError);
    }

    [Fact]
    public void ParseTracks_ShouldFail_WhenTrackEntryIsMissingInsteadOfSkippingIt()
    {
        // Arrange: header says tracks 1..3, but track 2 is absent from the entries.
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddTrack(3, 32000)
            .AddLeadOut(50000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadTocError);
    }

    [Fact]
    public void ParseTracks_ShouldFail_WhenTrackStartIsBeforeLba0()
    {
        // Arrange: MSF 00:00:00 maps to LBA -150, which Track.Create rejects.
        var toc = new TocBuilder()
            .AddTrack(1, -150)
            .AddTrack(2, 15000)
            .AddLeadOut(30000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsFailure.Should().BeTrue("an invalid track must not be silently dropped");
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadTocError);
        result.Error!.Value.Message.Should().Contain("track 1");
    }

    [Fact]
    public void ParseTracks_ShouldFail_WhenHeaderIsInvalid()
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddLeadOut(30000)
            .WithFirstTrack(2)
            .WithLastTrack(1)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadTocError);
    }

    [Fact]
    public void ParseTracks_ShouldKeepDataTrackType_WhenTrackIsData()
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddDataTrack(2, 30000)
            .AddLeadOut(40000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseTracks(toc);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value[0].Type.Should().Be(TrackType.Audio);
        result.Value[1].Type.Should().Be(TrackType.Data);
    }
}
