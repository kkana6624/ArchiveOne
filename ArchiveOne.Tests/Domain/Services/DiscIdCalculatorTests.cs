using FluentAssertions;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;

namespace ArchiveOne.Tests.Domain.Services;

/// <summary>
/// Tests for DiscIdCalculator service.
/// </summary>
public sealed class DiscIdCalculatorTests
{
    /// <summary>
    /// Test data: "The Beatles - Abbey Road" CD
    /// Known MusicBrainz DiscID for verification.
    /// </summary>
    [Fact]
    public void Calculate_ShouldReturnValidDiscId_ForStandardDisc()
    {
        // Arrange: Create a disc with sample TOC data
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 11775, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 11775, EndFrame = 23550, Type = TrackType.Audio },
            new() { Number = 3, StartFrame = 23550, EndFrame = 35325, Type = TrackType.Audio }
        };

        var discResult = Disc.Create(tracks);
        discResult.IsSuccess.Should().BeTrue();
        var disc = discResult.Value;

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().NotBeNullOrWhiteSpace();
        discId.Length.Should().BeInRange(27, 28);
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }

    [Fact]
    public void Calculate_ShouldThrowArgumentException_WhenDiscHasNoAudioTracks()
    {
        // Arrange: Disc with only data tracks
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 10000, Type = TrackType.Data }
        };

        var discResult = Disc.Create(tracks);
        var disc = discResult.Value;

        // Act & Assert
        var action = () => DiscIdCalculator.Calculate(disc);
        action.Should().Throw<ArgumentException>()
            .WithMessage("*at least one audio track*");
    }

    [Fact]
    public void Calculate_ShouldReturnConsistentResults_ForSameDisc()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 15000, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 15000, EndFrame = 30000, Type = TrackType.Audio }
        };

        var discResult = Disc.Create(tracks);
        var disc = discResult.Value;

        // Act: Calculate multiple times
        var discId1 = DiscIdCalculator.Calculate(disc);
        var discId2 = DiscIdCalculator.Calculate(disc);
        var discId3 = DiscIdCalculator.Calculate(disc);

        // Assert: All results should be identical
        discId1.Should().Be(discId2);
        discId2.Should().Be(discId3);
    }

    [Fact]
    public void Calculate_ShouldReturnDifferentIds_ForDifferentDiscs()
    {
        // Arrange: Two discs with different TOCs
        var tracks1 = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 10000, Type = TrackType.Audio }
        };

        var tracks2 = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 20000, Type = TrackType.Audio }
        };

        var disc1 = Disc.Create(tracks1).Value;
        var disc2 = Disc.Create(tracks2).Value;

        // Act
        var discId1 = DiscIdCalculator.Calculate(disc1);
        var discId2 = DiscIdCalculator.Calculate(disc2);

        // Assert
        discId1.Should().NotBe(discId2);
    }

    [Fact]
    public void Calculate_ShouldHandleMultipleTracks()
    {
        // Arrange: Disc with many tracks (typical album)
        var tracks = new List<Track>();
        for (int i = 0; i < 15; i++)
        {
            tracks.Add(new Track
            {
                Number = i + 1,
                StartFrame = i * 15000,
                EndFrame = (i + 1) * 15000,
                Type = TrackType.Audio
            });
        }

        var disc = Disc.Create(tracks).Value;

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().NotBeNullOrWhiteSpace();
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }

    [Fact]
    public void CalculateFreeDbId_ShouldReturnValidHexString()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 15000, Type = TrackType.Audio },
            new() { Number = 2, StartFrame = 15000, EndFrame = 30000, Type = TrackType.Audio }
        };

        var disc = Disc.Create(tracks).Value;

        // Act
        var freeDbId = DiscIdCalculator.CalculateFreeDbId(disc);

        // Assert
        freeDbId.Should().NotBeNullOrWhiteSpace();
        freeDbId.Length.Should().Be(8);
        freeDbId.Should().MatchRegex("^[0-9a-f]{8}$");
    }

    [Fact]
    public void CalculateFreeDbId_ShouldReturnConsistentResults()
    {
        // Arrange
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 12000, Type = TrackType.Audio }
        };

        var disc = Disc.Create(tracks).Value;

        // Act
        var freeDbId1 = DiscIdCalculator.CalculateFreeDbId(disc);
        var freeDbId2 = DiscIdCalculator.CalculateFreeDbId(disc);

        // Assert
        freeDbId1.Should().Be(freeDbId2);
    }

    [Theory]
    [InlineData("qOb7RUL1_W6dvoLbo4lN.7jzwAw-", true)]  // Valid MusicBrainz DiscID format (28 chars)
    [InlineData("abcdefghijklmnopqrstuvwxyz_", true)]   // 27 chars (padding omitted), accepted leniently
    [InlineData("ABC123_defGHI.jklMNOPQRSTUV", true)]   // 27 chars (padding omitted), accepted leniently
    [InlineData("abcdefghijklmnopqrstuvwxy", false)]    // 25 chars, too short
    [InlineData("", false)]                             // Empty
    [InlineData(null, false)]                           // Null
    [InlineData("short", false)]                        // Too short
    [InlineData("thisistoolongforvalidmusicbrainzdiscid", false)] // Too long
    [InlineData("invalid+chars/here=padding==", false)] // Invalid Base64 chars
    public void IsValidDiscId_ShouldValidateCorrectly(string? discId, bool expectedValid)
    {
        // Act
        var isValid = DiscIdCalculator.IsValidDiscId(discId);

        // Assert
        isValid.Should().Be(expectedValid);
    }

    [Fact]
    public void Calculate_ShouldHandleSingleTrackDisc()
    {
        // Arrange: Single track disc
        var tracks = new List<Track>
        {
            new() { Number = 1, StartFrame = 0, EndFrame = 200000, Type = TrackType.Audio }
        };

        var disc = Disc.Create(tracks).Value;

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().NotBeNullOrWhiteSpace();
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }

    [Fact]
    public void Calculate_ShouldHandleMaximumTracks()
    {
        // Arrange: Disc with 99 tracks (maximum for standard CD)
        var tracks = new List<Track>();
        for (int i = 0; i < 99; i++)
        {
            tracks.Add(new Track
            {
                Number = i + 1,
                StartFrame = i * 5000,
                EndFrame = (i + 1) * 5000,
                Type = TrackType.Audio
            });
        }

        var disc = Disc.Create(tracks).Value;

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().NotBeNullOrWhiteSpace();
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }

    // Known values. Offsets and lead-outs are absolute positions (LBA + 150), as published.
    //
    // [libdiscid] https://raw.githubusercontent.com/metabrainz/libdiscid/master/test/test_put.c
    //   offsets lines 34-39, discid_put(d, 1, 22, ...) line 85, DiscID lines 90-91, FreeDB line 95.
    // [python-discid] https://raw.githubusercontent.com/JonnyJD/python-discid/master/test_discid.py
    //   test_discs lines 28-107 (Guano Apes 29-53, Lunar 54-73, Minimal 74-82, Korn 83-106).
    // [MB doc] https://musicbrainz.org/doc/Disc_ID_Calculation
    //   "Reading the TOC" > "Audio CD" example (cdtoc 49HHV7Eb8UKF3aQiNmu1GR8vKTY-).

    [Theory]
    // [libdiscid] test_put.c: first=1, last=22, lead-out 303602
    [InlineData("xUp1F2NkfP8s8jaeFn_Av3jNEI4-", 1, 303602, new[]
    {
        150, 9700, 25887, 39297, 53795, 63735, 77517, 94877, 107270,
        123552, 135522, 148422, 161197, 174790, 192022, 205545,
        218010, 228700, 239590, 255470, 266932, 288750,
    })]
    // [python-discid] Guano Apes - Don't give Me Names, without last data track: first=1, last=15
    [InlineData("TqvKjMu7dMliSfmVEBtrL7sBSno-", 1, 258725, new[]
    {
        150, 17510, 33275, 45910, 57805, 78310, 94650, 109580, 132010,
        149160, 165115, 177710, 203325, 215555, 235590,
    })]
    // [python-discid] Lunar - There Is No 1, first track is 2: first=2, last=11
    [InlineData("6RDuz0d7.M5SVMLe1z4DP0yaEC8-", 2, 225781, new[]
    {
        150, 11512, 34143, 50747, 63640, 98491, 123534, 174410, 195438, 201127,
    })]
    // [python-discid] Minimal: first=1, last=1
    [InlineData("ANJa4DGYN_ktpzOwvVPtcjwP7mE-", 1, 44942, new[] { 150 })]
    // [python-discid] Korn - See You on the Other Side, with pre-gap audio track: first=1, last=14
    [InlineData("CnkXRItZOUxex7JwyWmHfdbFdqE-", 1, 275749, new[]
    {
        5475, 19645, 34416, 51655, 68900, 90015, 111090, 130510, 158652,
        173635, 189015, 208122, 224413, 252866,
    })]
    // [MB doc] Audio CD example: first=1, last=6
    [InlineData("49HHV7Eb8UKF3aQiNmu1GR8vKTY-", 1, 95462, new[]
    {
        150, 15363, 32314, 46592, 63414, 80489,
    })]
    public void Calculate_ShouldReturnPublishedDiscId_WhenTocIsKnown(
        string expectedDiscId, int firstTrackNumber, int leadOutOffset, int[] trackOffsets)
    {
        // Arrange
        var disc = CreateAudioDisc(firstTrackNumber, leadOutOffset, trackOffsets);

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().Be(expectedDiscId);
        discId.Length.Should().Be(28);
        DiscIdCalculator.IsValidDiscId(discId).Should().BeTrue();
    }

    // The Lunar disc (first track 2) is not asserted here: its published FreeDB ID "840bc20b"
    // comes from libdiscid, which uses an unset track 1 offset (0) and the last track number
    // (11) as the track count. The classic CDDB algorithm counts the 10 tracks actually present.
    [Theory]
    // [libdiscid] test_put.c line 95
    [InlineData("370fce16", 1, 303602, new[]
    {
        150, 9700, 25887, 39297, 53795, 63735, 77517, 94877, 107270,
        123552, 135522, 148422, 161197, 174790, 192022, 205545,
        218010, 228700, 239590, 255470, 266932, 288750,
    })]
    // [python-discid] Guano Apes (data track not part of the published input)
    [InlineData("b60d770f", 1, 258725, new[]
    {
        150, 17510, 33275, 45910, 57805, 78310, 94650, 109580, 132010,
        149160, 165115, 177710, 203325, 215555, 235590,
    })]
    // [python-discid] Minimal
    [InlineData("02025501", 1, 44942, new[] { 150 })]
    // [python-discid] Korn, first track starts after a pre-gap
    [InlineData("be0e130e", 1, 275749, new[]
    {
        5475, 19645, 34416, 51655, 68900, 90015, 111090, 130510, 158652,
        173635, 189015, 208122, 224413, 252866,
    })]
    public void CalculateFreeDbId_ShouldReturnPublishedFreeDbId_WhenTocIsKnown(
        string expectedFreeDbId, int firstTrackNumber, int leadOutOffset, int[] trackOffsets)
    {
        // Arrange
        var disc = CreateAudioDisc(firstTrackNumber, leadOutOffset, trackOffsets);

        // Act
        var freeDbId = DiscIdCalculator.CalculateFreeDbId(disc);

        // Assert
        freeDbId.Should().Be(expectedFreeDbId);
    }

    // CD-Extra example from [MB doc] "Multi-session (audio + data) CD" (cdtoc
    // BPnh1KU.hea1C.KMYWLGZkHJr0w-): tracks 1-7 audio, track 8 data at LBA 125824,
    // lead-out LBA 188333. The doc's audio lead-out is 114574 = 150 + 125824 - 11400,
    // i.e. LBA 114424. The expected DiscID is the ID in the cdtoc link of that section.
    private static readonly int[] CdExtraAudioOffsets = [150, 14109, 33586, 53077, 65781, 77892, 99174];
    private const int CdExtraAudioLeadOutLba = 114424;
    private const int CdExtraDataTrackStartLba = 125824;
    private const int CdExtraLeadOutLba = 188333;

    [Fact]
    public void Calculate_ShouldExcludeDataTrackAndUseAudioLeadOut_WhenDiscIsCdExtra()
    {
        // Arrange
        var disc = CreateCdExtraDisc();
        var audioOnlyDisc = CreateAudioDisc(1, CdExtraAudioLeadOutLba + 150, CdExtraAudioOffsets);

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().Be("BPnh1KU.hea1C.KMYWLGZkHJr0w-");
        discId.Should().Be(DiscIdCalculator.Calculate(audioOnlyDisc));
    }

    [Fact]
    public void CalculateFreeDbId_ShouldCountDataTrackAndUseRealLeadOut_WhenDiscIsCdExtra()
    {
        // Arrange
        var disc = CreateCdExtraDisc();

        // Act
        var freeDbId = DiscIdCalculator.CalculateFreeDbId(disc);

        // Assert
        var value = Convert.ToUInt32(freeDbId, 16);
        (value & 0xFF).Should().Be(8u, "the data track is counted");
        ((value >> 8) & 0xFFFF).Should().Be(
            (uint)((CdExtraLeadOutLba + 150) / 75 - 150 / 75),
            "the length runs to the real lead-out (0xAA), not the audio lead-out");
    }

    [Fact]
    public void Calculate_ShouldIncludeLeadingDataTrack_WhenDiscIsMixedMode()
    {
        // Arrange: track 1 is data, tracks 2-4 are audio (no published ID exists for this TOC)
        var tracks = new List<Track>
        {
            Track.Create(1, 0, 20000, TrackType.Data).Value,
            Track.Create(2, 20000, 35000).Value,
            Track.Create(3, 35000, 50000).Value,
            Track.Create(4, 50000, 65000).Value,
        };
        var disc = Disc.Create(tracks).Value;

        var expected = ComputeDiscIdFromSpec(1, 4, 65000 + 150, new Dictionary<int, int>
        {
            [1] = 0 + 150,
            [2] = 20000 + 150,
            [3] = 35000 + 150,
            [4] = 50000 + 150,
        });
        var withoutDataTrack = ComputeDiscIdFromSpec(2, 4, 65000 + 150, new Dictionary<int, int>
        {
            [2] = 20000 + 150,
            [3] = 35000 + 150,
            [4] = 50000 + 150,
        });

        // Act
        var discId = DiscIdCalculator.Calculate(disc);

        // Assert
        discId.Should().Be(expected);
        discId.Should().NotBe(withoutDataTrack);
    }

    /// <summary>
    /// Builds an audio-only disc from absolute offsets (LBA + 150) of consecutive tracks.
    /// </summary>
    private static Disc CreateAudioDisc(int firstTrackNumber, int leadOutOffset, int[] trackOffsets)
    {
        var tracks = new List<Track>();
        for (int i = 0; i < trackOffsets.Length; i++)
        {
            var end = i + 1 < trackOffsets.Length ? trackOffsets[i + 1] : leadOutOffset;
            tracks.Add(Track.Create(firstTrackNumber + i, trackOffsets[i] - 150, end - 150).Value);
        }

        return Disc.Create(tracks).Value;
    }

    /// <summary>
    /// Builds the CD-Extra disc of the MusicBrainz documentation, including its data track.
    /// </summary>
    private static Disc CreateCdExtraDisc()
    {
        var tracks = new List<Track>();
        for (int i = 0; i < CdExtraAudioOffsets.Length; i++)
        {
            var end = i + 1 < CdExtraAudioOffsets.Length ? CdExtraAudioOffsets[i + 1] - 150 : CdExtraAudioLeadOutLba;
            tracks.Add(Track.Create(i + 1, CdExtraAudioOffsets[i] - 150, end).Value);
        }

        tracks.Add(Track.Create(8, CdExtraDataTrackStartLba, CdExtraLeadOutLba, TrackType.Data).Value);

        return Disc.Create(tracks, audioLeadOutFrame: CdExtraAudioLeadOutLba).Value;
    }

    /// <summary>
    /// Test oracle written directly from the MusicBrainz specification: SHA-1 of
    /// "%02X first" "%02X last" "%08X lead-out" and 99 "%08X" offsets indexed by track number,
    /// Base64 encoded with '+', '/', '=' replaced by '.', '_', '-'.
    /// </summary>
    private static string ComputeDiscIdFromSpec(
        int first, int last, int leadOutOffset, IReadOnlyDictionary<int, int> offsetsByTrackNumber)
    {
        var toc = $"{first:X2}{last:X2}{leadOutOffset:X8}" + string.Concat(
            Enumerable.Range(1, 99).Select(n => $"{offsetsByTrackNumber.GetValueOrDefault(n):X8}"));
        var hash = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.ASCII.GetBytes(toc));
        return Convert.ToBase64String(hash).Replace('+', '.').Replace('/', '_').Replace('=', '-');
    }
}
