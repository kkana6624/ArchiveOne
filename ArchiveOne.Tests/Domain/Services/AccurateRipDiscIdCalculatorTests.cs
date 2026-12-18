using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Tests.Domain.Services;

/// <summary>
/// Tests for AccurateRipDiscIdCalculator (ADR 003 section 1.4 / 1.5).
/// </summary>
public sealed class AccurateRipDiscIdCalculatorTests
{
    [Fact]
    public void Calculate_ShouldReturnHandComputedIds_ForAudioDisc()
    {
        // Audio starts 0, 1000, 2500 ; lead-out 4000
        // id1 = 0 + 1000 + 2500 + 4000 = 7500 = 0x1d4c
        // id2 = max(0,1)*1 + 1000*2 + 2500*3 + 4000*4 = 25501 = 0x639d
        // cddb: digit sums of 2 s, 15 s, 35 s = 16 ; length 55 - 2 = 53 ; 3 tracks -> 0x10003503
        var disc = CreateDisc(
            Audio(1, 0, 1000),
            Audio(2, 1000, 2500),
            Audio(3, 2500, 4000));

        var result = AccurateRipDiscIdCalculator.Calculate(disc);

        result.IsSuccess.Should().BeTrue();
        result.Value.AudioTrackCount.Should().Be(3);
        result.Value.Id1.Should().Be(0x1d4cu);
        result.Value.Id2.Should().Be(0x639du);
        result.Value.CddbId.Should().Be(0x10003503u);
    }

    [Fact]
    public void Calculate_ShouldCountLba0AsOneInId2()
    {
        // Single track 0..4000: id2 = 1*1 + 4000*2 ; a track 1 at LBA 1 gives the same id2
        var atZero = AccurateRipDiscIdCalculator.Calculate(CreateDisc(Audio(1, 0, 4000)));
        var atOne = AccurateRipDiscIdCalculator.Calculate(CreateDisc(Audio(1, 1, 4000)));

        atZero.Value.Id2.Should().Be(8001u);
        atOne.Value.Id2.Should().Be(8001u);
        atZero.Value.Id1.Should().Be(4000u);
        atOne.Value.Id1.Should().Be(4001u);
    }

    [Fact]
    public void Calculate_ShouldUseCddbIdOfDiscIdCalculator()
    {
        var disc = CreateDisc(Audio(1, 0, 20000), Audio(2, 20000, 45000));

        var result = AccurateRipDiscIdCalculator.Calculate(disc);

        result.Value.CddbId.ToString("x8").Should().Be(DiscIdCalculator.CalculateFreeDbId(disc));
    }

    [Fact]
    public void Calculate_CdExtra_ShouldUseTrueLeadOutAndSkipDataTrack()
    {
        // Audio 0..1000, 1000..2500 ; data track 3 at 13900..20000 (true lead-out 20000)
        // id1 = 0 + 1000 + 20000 = 21000 ; id2 = 1*1 + 1000*2 + 20000*3 = 62001
        var disc = CreateDisc(
            Audio(1, 0, 1000),
            Audio(2, 1000, 2500),
            Data(3, 13900, 20000));

        var result = AccurateRipDiscIdCalculator.Calculate(disc);

        result.IsSuccess.Should().BeTrue();
        result.Value.AudioTrackCount.Should().Be(2);
        result.Value.Id1.Should().Be(21000u);
        result.Value.Id2.Should().Be(62001u);
    }

    /// <summary>
    /// Enhanced CD example verified with EAC, from arver doc/data_track.md (arcctgx/arver @ f66afcf4,
    /// "AccurateRip disc IDs" and "FreeDB disc ID"). arver prints its offsets with the 150-frame
    /// lead-in included; they are converted to LBA (minus 150) here. Expected values are the ones
    /// printed there: ('00164419', '00b9f6e2') and '9e11600b'.
    /// </summary>
    [Fact]
    public void Calculate_ShouldMatchEacVerifiedEnhancedCd_FromArverDoc()
    {
        int[] audioStarts = [150, 12767, 40487, 63225, 93410, 118115, 151865, 184340, 215260, 247455];
        const int sectors = 270335;      // end of the audio session
        const int dataTrackStart = 281735;
        const int trueLeadOut = 333801;

        var tracks = new List<Track>();
        for (int i = 0; i < audioStarts.Length; i++)
        {
            int end = i + 1 < audioStarts.Length ? audioStarts[i + 1] : sectors;
            tracks.Add(Audio(i + 1, audioStarts[i] - 150, end - 150));
        }
        tracks.Add(Data(11, dataTrackStart - 150, trueLeadOut - 150));
        var disc = CreateDisc(tracks.ToArray());

        var result = AccurateRipDiscIdCalculator.Calculate(disc);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id1.Should().Be(0x00164419u);
        result.Value.Id2.Should().Be(0x00b9f6e2u);
        result.Value.CddbId.Should().Be(0x9e11600bu);
        result.Value.ToDatabasePath().Should().Be("accuraterip/9/1/4/dBAR-010-00164419-00b9f6e2-9e11600b.bin");
    }

    [Fact]
    public void Calculate_ShouldFailAsUnsupported_WhenFirstTrackIsData()
    {
        var disc = CreateDisc(
            Data(1, 0, 10000),
            Audio(2, 10000, 20000));

        var result = AccurateRipDiscIdCalculator.Calculate(disc);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.AccurateRipUnsupportedDisc);
    }

    [Fact]
    public void Calculate_ShouldFail_WhenDiscHasNoTracks()
    {
        var result = AccurateRipDiscIdCalculator.Calculate(default);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.NoAudioTracks);
    }

    [Fact]
    public void ToDatabasePath_ShouldUseLowercaseZeroPaddedHex()
    {
        var id = new AccurateRipDiscId(AudioTrackCount: 3, Id1: 0x1d4cu, Id2: 0x639du, CddbId: 0x10003503u);

        id.ToDatabasePath().Should().Be("accuraterip/c/4/d/dBAR-003-00001d4c-0000639d-10003503.bin");
    }

    [Fact]
    public void ToDatabasePath_ShouldUseZeroNibbles()
    {
        var id = new AccurateRipDiscId(AudioTrackCount: 12, Id1: 0xABC0_0000u, Id2: 0xFFu, CddbId: 0u);

        id.ToDatabasePath().Should().Be("accuraterip/0/0/0/dBAR-012-abc00000-000000ff-00000000.bin");
    }

    private static Track Audio(int number, int start, int end) =>
        Track.Create(number, start, end, TrackType.Audio).Value;

    private static Track Data(int number, int start, int end) =>
        Track.Create(number, start, end, TrackType.Data).Value;

    private static Disc CreateDisc(params Track[] tracks)
    {
        var result = Disc.Create(tracks);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }
}
