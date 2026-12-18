using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Tests.Domain.Services;

/// <summary>
/// Tests for AccurateRipMatcher (ADR 003 section 1.6 / 4.1).
/// </summary>
public sealed class AccurateRipMatcherTests
{
    private static readonly AccurateRipDiscId DiscId = new(AudioTrackCount: 2, Id1: 0x11u, Id2: 0x22u, CddbId: 0x33u);

    private static readonly AccurateRipTrackChecksum Track1 = new(V1: 0xA1u, V2: 0xB1u);
    private static readonly AccurateRipTrackChecksum Track2 = new(V1: 0xA2u, V2: 0xB2u);

    [Fact]
    public void Match_ShouldReportV1Match()
    {
        var response = Parse(Chunk((10, 0xA1u), (4, 0xA2u)));

        var verdicts = Match(response);

        verdicts[0].Status.Should().Be(AccurateRipTrackStatus.Match);
        verdicts[0].Version.Should().Be(AccurateRipChecksumVersion.V1);
        verdicts[0].Confidence.Should().Be(10);
        verdicts[0].ChunkIndex.Should().Be(0);
        verdicts[0].Computed.Should().Be(Track1);
        verdicts[1].Status.Should().Be(AccurateRipTrackStatus.Match);
        verdicts[1].Confidence.Should().Be(4);
    }

    [Fact]
    public void Match_ShouldReportV2Match()
    {
        var response = Parse(Chunk((3, 0xB1u), (3, 0xB2u)));

        var verdicts = Match(response);

        verdicts.Should().AllSatisfy(v =>
        {
            v.Status.Should().Be(AccurateRipTrackStatus.Match);
            v.Version.Should().Be(AccurateRipChecksumVersion.V2);
            v.Confidence.Should().Be(3);
        });
    }

    [Fact]
    public void Match_ShouldPickHighestConfidenceAcrossChunks()
    {
        // V1 matches chunk 0 (conf 2); V2 matches chunk 2 (conf 9); chunk 1 is another pressing
        var response = Parse(
            Chunk((2, 0xA1u), (1, 0xA2u)),
            Chunk((50, 0xEEu), (50, 0xEEu)),
            Chunk((9, 0xB1u), (1, 0xB2u)));

        var verdicts = Match(response);

        verdicts[0].Status.Should().Be(AccurateRipTrackStatus.Match);
        verdicts[0].Version.Should().Be(AccurateRipChecksumVersion.V2);
        verdicts[0].Confidence.Should().Be(9);
        verdicts[0].ChunkIndex.Should().Be(2);

        // Equal confidence: the earlier chunk wins
        verdicts[1].Confidence.Should().Be(1);
        verdicts[1].ChunkIndex.Should().Be(0);
        verdicts[1].Version.Should().Be(AccurateRipChecksumVersion.V1);
    }

    [Fact]
    public void Match_ShouldReportMismatchWithHighestConfidencePresent()
    {
        var response = Parse(
            Chunk((7, 0xEEu), (1, 0xA2u)),
            Chunk((12, 0xEFu), (1, 0xEFu)));

        var verdicts = Match(response);

        verdicts[0].Status.Should().Be(AccurateRipTrackStatus.Mismatch);
        verdicts[0].Confidence.Should().Be(12);
        verdicts[0].Version.Should().BeNull();
        verdicts[0].ChunkIndex.Should().BeNull();
        verdicts[0].Computed.Should().Be(Track1);
        verdicts[1].Status.Should().Be(AccurateRipTrackStatus.Match);
    }

    [Fact]
    public void Match_ShouldIgnoreChunksWithDifferentIds()
    {
        var response = AccurateRipResponseParser.Parse(AccurateRipTestData.Response(
            AccurateRipTestData.Chunk(2, 0x99u, 0x22u, 0x33u, (5, 0xA1u, 0u), (5, 0xA2u, 0u)),
            AccurateRipTestData.Chunk(2, 0x11u, 0x99u, 0x33u, (5, 0xA1u, 0u), (5, 0xA2u, 0u)),
            AccurateRipTestData.Chunk(2, 0x11u, 0x22u, 0x99u, (5, 0xA1u, 0u), (5, 0xA2u, 0u)),
            AccurateRipTestData.Chunk(1, 0x11u, 0x22u, 0x33u, (5, 0xA1u, 0u)))).Value;

        var verdicts = Match(response);

        verdicts.Should().AllSatisfy(v =>
        {
            v.Status.Should().Be(AccurateRipTrackStatus.NotPresent);
            v.Confidence.Should().Be(0);
        });
    }

    [Fact]
    public void Match_ShouldTreatCrcZeroAsNoData()
    {
        var response = Parse(Chunk((0, 0u), (3, 0xEEu)));

        var verdicts = Match(response);

        verdicts[0].Status.Should().Be(AccurateRipTrackStatus.NotPresent);
        verdicts[0].Confidence.Should().Be(0);
        verdicts[1].Status.Should().Be(AccurateRipTrackStatus.Mismatch);
        verdicts[1].Confidence.Should().Be(3);
    }

    [Fact]
    public void Match_ShouldNotMatchComputedZeroAgainstNoDataEntry()
    {
        var silent = new AccurateRipTrackChecksum(0u, 0u);
        var response = Parse(Chunk((4, 0u), (4, 0xA2u)));

        var result = AccurateRipMatcher.Match(DiscId, [silent, Track2], response);

        result.Value[0].Status.Should().Be(AccurateRipTrackStatus.NotPresent);
    }

    [Fact]
    public void Match_ShouldFail_WhenChecksumCountDiffersFromDiscId()
    {
        var response = Parse(Chunk((1, 0xA1u), (1, 0xA2u)));

        var result = AccurateRipMatcher.Match(DiscId, [Track1], response);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    [Fact]
    public void MatchTrack_ShouldEqualTheWholeDiscVerdictOfThatTrack()
    {
        var response = Parse(
            Chunk((2, 0xA1u), (1, 0xEEu)),
            Chunk((9, 0xB1u), (7, 0xEFu)));
        var whole = Match(response);

        var first = AccurateRipMatcher.MatchTrack(DiscId, 0, Track1, response);
        var second = AccurateRipMatcher.MatchTrack(DiscId, 1, Track2, response);

        first.Value.Should().Be(whole[0]);
        second.Value.Should().Be(whole[1]);
        second.Value.Status.Should().Be(AccurateRipTrackStatus.Mismatch);
        second.Value.Confidence.Should().Be(7);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void MatchTrack_ShouldFail_WhenIndexIsOutsideTheDisc(int index)
    {
        var response = Parse(Chunk((1, 0xA1u), (1, 0xA2u)));

        var result = AccurateRipMatcher.MatchTrack(DiscId, index, Track1, response);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.InvalidOperation);
    }

    private static IReadOnlyList<AccurateRipTrackVerdict> Match(AccurateRipResponse response)
    {
        var result = AccurateRipMatcher.Match(DiscId, [Track1, Track2], response);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    private static byte[] Chunk(params (int Confidence, uint Crc)[] tracks) =>
        AccurateRipTestData.Chunk(tracks.Length, DiscId.Id1, DiscId.Id2, DiscId.CddbId,
            tracks.Select(t => (t.Confidence, t.Crc, 0u)).ToArray());

    private static AccurateRipResponse Parse(params byte[][] chunks)
    {
        var result = AccurateRipResponseParser.Parse(AccurateRipTestData.Response(chunks));
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }
}
