using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Domain.Entities;

/// <summary>
/// Tests for TrackReadPlan: the physical sectors to read for a track under a read offset
/// (ADR 003 sections 3.1 and 3.3). The expected values are the worked examples of ADR 3.1.
/// </summary>
public class TrackReadPlanTests
{
    private static readonly Track MiddleTrack = Track.Create(2, 1000, 2500).Value;

    private static OffsetReadContext Context(int offset) => OffsetReadContext.Create(offset, 0, 4000).Value;

    [Theory]
    // offset, first sector, end sector (exclusive), skip bytes
    [InlineData(0, 1000, 2500, 0)]
    [InlineData(6, 1000, 2501, 6 * 4)]          // S..E, tail 2328 bytes discarded
    [InlineData(667, 1001, 2502, 79 * 4)]       // S+1..E+1, tail 2036 bytes discarded
    [InlineData(-54, 999, 2500, 534 * 4)]       // S-1..E-1, tail 216 bytes discarded
    [InlineData(-589, 998, 2499, 587 * 4)]      // S-2..E-2, tail 4 bytes discarded
    [InlineData(588, 1001, 2501, 0)]            // whole sector: no extra sector
    [InlineData(-1176, 998, 2498, 0)]
    public void Create_ShouldComputeShiftedSectorRange(int offset, int first, int end, int skip)
    {
        var plan = TrackReadPlan.Create(MiddleTrack, Context(offset)).Value;

        plan.FirstSector.Should().Be(first);
        plan.EndSector.Should().Be(end);
        plan.SkipBytes.Should().Be(skip);
        plan.OutputBytes.Should().Be(1500L * CdAudio.BytesPerRawSector);
        plan.ReadStartSector.Should().Be(first);
        plan.ReadEndSector.Should().Be(end);
        plan.ZeroFilledSamples.Should().Be(0);

        // The physical range always covers the skip plus the output.
        ((long)(plan.EndSector - plan.FirstSector) * CdAudio.BytesPerRawSector)
            .Should().BeGreaterThanOrEqualTo(plan.SkipBytes + plan.OutputBytes);
    }

    [Theory]
    [InlineData(-54, 54)]
    [InlineData(-589, 589)]
    [InlineData(-2939, 2939)]
    public void Create_ShouldZeroFillHead_ForFirstTrackAtLbaZero(int offset, int zeros)
    {
        var plan = TrackReadPlan.Create(Track.Create(1, 0, 1000).Value, Context(offset)).Value;

        plan.LeadingZeroSamples.Should().Be(zeros);
        plan.TrailingZeroSamples.Should().Be(0);
        plan.ZeroFilledSamples.Should().Be(zeros);
        plan.ReadStartSector.Should().Be(0);
        plan.FirstSector.Should().BeNegative();
    }

    [Theory]
    [InlineData(6, 6)]
    [InlineData(667, 667)]
    [InlineData(2939, 2939)]
    public void Create_ShouldZeroFillTail_ForLastTrackAtLeadOut(int offset, int zeros)
    {
        var plan = TrackReadPlan.Create(Track.Create(3, 2500, 4000).Value, Context(offset)).Value;

        plan.LeadingZeroSamples.Should().Be(0);
        plan.TrailingZeroSamples.Should().Be(zeros);
        plan.ZeroFilledSamples.Should().Be(zeros);
        plan.ReadEndSector.Should().Be(4000);
        plan.EndSector.Should().BeGreaterThan(4000);
    }

    [Fact]
    public void Create_ShouldNotZeroFill_WhenHtoaPrecedesTrackOne()
    {
        var plan = TrackReadPlan.Create(Track.Create(1, 300, 1000).Value, Context(-589)).Value;

        plan.ZeroFilledSamples.Should().Be(0);
        plan.ReadStartSector.Should().Be(298);
    }

    [Fact]
    public void Create_ShouldReadExactlyTheTrack_WithNoneContext()
    {
        var plan = TrackReadPlan.Create(MiddleTrack, OffsetReadContext.None).Value;

        plan.ReadStartSector.Should().Be(1000);
        plan.ReadEndSector.Should().Be(2500);
        plan.SkipBytes.Should().Be(0);
        plan.ZeroFilledSamples.Should().Be(0);
    }

    [Fact]
    public void Create_ShouldFail_WhenTrackLiesOutsideBounds()
    {
        var context = OffsetReadContext.Create(0, 1000, 2500).Value;

        TrackReadPlan.Create(Track.Create(1, 0, 1000).Value, context).IsFailure.Should().BeTrue();
        TrackReadPlan.Create(Track.Create(3, 2500, 4000).Value, context).IsFailure.Should().BeTrue();
    }
}
