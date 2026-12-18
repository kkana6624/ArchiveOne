using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

/// <summary>
/// Tests for OffsetReadContext: the read offset range and the readable bounds of a disc
/// (ADR 003 sections 2.1 and 3.3).
/// </summary>
public class OffsetReadContextTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-54)]
    [InlineData(2939)]
    [InlineData(-2939)]
    public void Create_ShouldAcceptOffset_WithinRange(int offset)
    {
        var result = OffsetReadContext.Create(offset, 0, 1000);

        result.IsSuccess.Should().BeTrue();
        result.Value.ReadOffsetSamples.Should().Be(offset);
        result.Value.LowerBoundLba.Should().Be(0);
        result.Value.UpperBoundLba.Should().Be(1000);
    }

    [Theory]
    [InlineData(2940)]
    [InlineData(-2940)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void Create_ShouldRejectOffset_OutsideRange(int offset)
    {
        var result = OffsetReadContext.Create(offset, 0, 1000);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidReadOffset);
        result.Error.Value.Message.Should().Contain("2939");
    }

    [Theory]
    [InlineData(-1, 1000)]
    [InlineData(500, 500)]
    [InlineData(600, 500)]
    public void Create_ShouldRejectInvalidBounds(int lower, int upper)
    {
        var result = OffsetReadContext.Create(0, lower, upper);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    [Fact]
    public void None_ShouldHaveZeroOffset()
    {
        OffsetReadContext.None.ReadOffsetSamples.Should().Be(0);
    }

    [Fact]
    public void ForDisc_ShouldUseLbaZeroAndAudioLeadOut_WhenFirstTrackIsAudio()
    {
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 300, 1000).Value, // HTOA: track 1 index 01 after LBA 0
            Track.Create(2, 1000, 2500).Value,
        }).Value;

        var result = OffsetReadContext.ForDisc(disc, -589);

        result.IsSuccess.Should().BeTrue();
        result.Value.ReadOffsetSamples.Should().Be(-589);
        result.Value.LowerBoundLba.Should().Be(0);
        result.Value.UpperBoundLba.Should().Be(2500);
    }

    [Fact]
    public void ForDisc_ShouldUseFirstAudioTrackStart_WhenFirstTrackIsData()
    {
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 0, 1000, TrackType.Data).Value,
            Track.Create(2, 1000, 2500).Value,
            Track.Create(3, 2500, 4000).Value,
        }).Value;

        var result = OffsetReadContext.ForDisc(disc, 6);

        result.Value.LowerBoundLba.Should().Be(1000);
        result.Value.UpperBoundLba.Should().Be(4000);
    }

    [Fact]
    public void ForDisc_ShouldUseFirstSessionEnd_ForCdExtra()
    {
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 0, 1000).Value,
            Track.Create(2, 1000, 2000).Value,
            Track.Create(3, 13400, 20000, TrackType.Data).Value,
        }, audioLeadOutFrame: 2000).Value;

        var result = OffsetReadContext.ForDisc(disc, 667);

        result.Value.LowerBoundLba.Should().Be(0);
        result.Value.UpperBoundLba.Should().Be(2000);
    }

    [Fact]
    public void ForDisc_ShouldRejectOffset_OutsideRange()
    {
        var disc = Disc.Create(new[] { Track.Create(1, 0, 1000).Value }).Value;

        OffsetReadContext.ForDisc(disc, 2940).Error!.Value.Code.Should().Be(ErrorCodes.InvalidReadOffset);
        OffsetReadContext.ForDisc(disc, -2940).Error!.Value.Code.Should().Be(ErrorCodes.InvalidReadOffset);
    }
}
