using FluentAssertions;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Infrastructure.Hardware.Native;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Tests.Infrastructure.Hardware;

/// <summary>
/// Tests for CD-Extra (Enhanced CD), Mixed Mode and multisession handling in
/// <see cref="WindowsCdRomInterop.ParseDisc"/> and <see cref="WindowsCdRomInterop.ParseFirstSessionLeadOut"/>.
/// </summary>
public sealed class WindowsCdRomInteropMultisessionTests
{
    // CD-Extra layout: 10 audio tracks of 20,000 frames in session 1, data track 11 in session 2.
    private const int AudioTrackLength = 20000;
    private const int LastAudioTrackStart = 9 * AudioTrackLength;   // 180,000
    private const int DataTrackStart = 211400;
    private const int DiscLeadOut = 240000;

    // A realistic first-session lead-out that differs from DataTrackStart - 11,400 (= 200,000),
    // so the tests can tell whether A2 or the fallback rule was used.
    private const int FirstSessionLeadOut = 199850;

    private static CDROM_TOC BuildCdExtraToc()
    {
        var builder = new TocBuilder();
        for (int number = 1; number <= 10; number++)
        {
            builder.AddTrack(number, (number - 1) * AudioTrackLength);
        }

        return builder
            .AddDataTrack(11, DataTrackStart)
            .AddLeadOut(DiscLeadOut)
            .Build();
    }

    private static byte[] BuildCdExtraFullToc() =>
        new FullTocBuilder()
            .AddFirstTrackPoint(1, 1)
            .AddLastTrackPoint(1, 10)
            .AddSessionLeadOut(1, FirstSessionLeadOut)
            .AddTrackPoint(1, 1, 0)
            .AddTrackPoint(1, 10, LastAudioTrackStart)
            .AddFirstTrackPoint(2, 11, FullTocBuilder.DataControl)
            .AddLastTrackPoint(2, 11, FullTocBuilder.DataControl)
            .AddSessionLeadOut(2, DiscLeadOut)
            .AddTrackPoint(2, 11, DataTrackStart, FullTocBuilder.DataControl)
            .Build();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParseDisc_ShouldUseLeadOutForLastTrack_WhenDiscIsNormalAudioCd(bool hasFullToc)
    {
        // Arrange
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddTrack(2, 15000)
            .AddTrack(3, 32000)
            .AddLeadOut(50000)
            .Build();
        int? firstSessionLeadOut = hasFullToc
            ? WindowsCdRomInterop.ParseFirstSessionLeadOut(new FullTocBuilder().AddSessionLeadOut(1, 50000).Build())
            : null;
        var logger = new RecordingLogger();

        // Act
        var result = WindowsCdRomInterop.ParseDisc(toc, firstSessionLeadOut, logger);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var disc = result.Value;
        disc.Tracks.Select(t => (t.StartFrame, t.EndFrame)).Should().Equal(
            (0, 15000), (15000, 32000), (32000, 50000));
        disc.AudioLeadOutFrame.Should().Be(50000);
        disc.HasDataTracks.Should().BeFalse();
        logger.Entries.Should().BeEmpty("no fallback rule applies to a plain audio CD");
    }

    [Fact]
    public void ParseDisc_ShouldEndLastAudioTrackAtFirstSessionLeadOut_WhenCdExtraHasFullToc()
    {
        // Arrange
        var toc = BuildCdExtraToc();
        int? firstSessionLeadOut = WindowsCdRomInterop.ParseFirstSessionLeadOut(BuildCdExtraFullToc());
        var logger = new RecordingLogger();

        // Act
        var result = WindowsCdRomInterop.ParseDisc(toc, firstSessionLeadOut, logger);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var disc = result.Value;
        disc.Tracks.Should().HaveCount(11);

        var lastAudio = disc.Tracks[9];
        lastAudio.Number.Should().Be(10);
        lastAudio.StartFrame.Should().Be(LastAudioTrackStart);
        lastAudio.EndFrame.Should().Be(FirstSessionLeadOut, "the session gap must not be part of the audio track");

        var dataTrack = disc.Tracks[10];
        dataTrack.Number.Should().Be(11);
        dataTrack.IsDataTrack.Should().BeTrue();
        dataTrack.StartFrame.Should().Be(DataTrackStart);
        dataTrack.EndFrame.Should().Be(DiscLeadOut);

        disc.Tracks.Take(9).Select(t => t.EndFrame - t.StartFrame).Should().OnlyContain(l => l == AudioTrackLength);
        disc.AudioLeadOutFrame.Should().Be(FirstSessionLeadOut);
        disc.HasDataTracks.Should().BeTrue();
        logger.Entries.Should().BeEmpty("the fallback rule is not needed when FULL_TOC is available");
    }

    [Fact]
    public void ParseDisc_ShouldUseSessionGapRuleAndLog_WhenCdExtraHasNoFullToc()
    {
        // Arrange
        var toc = BuildCdExtraToc();
        var logger = new RecordingLogger();

        // Act
        var result = WindowsCdRomInterop.ParseDisc(toc, firstSessionLeadOutLba: null, logger);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var disc = result.Value;
        int expectedEnd = DataTrackStart - WindowsCdRomInterop.SessionGapFrames;
        expectedEnd.Should().Be(200000);

        disc.Tracks[9].EndFrame.Should().Be(expectedEnd);
        disc.Tracks[10].StartFrame.Should().Be(DataTrackStart);
        disc.Tracks[10].EndFrame.Should().Be(DiscLeadOut);
        disc.AudioLeadOutFrame.Should().Be(expectedEnd);
        disc.HasDataTracks.Should().BeTrue();

        logger.Entries.Should().ContainSingle();
        logger.Entries[0].Message.Should().Contain("session gap rule")
            .And.Contain("track 10")
            .And.Contain(expectedEnd.ToString());
    }

    [Fact]
    public void ParseDisc_ShouldWarnAndUseSessionGapRule_WhenFirstSessionLeadOutIsAfterDataTrackStart()
    {
        // Arrange
        var toc = BuildCdExtraToc();
        var logger = new RecordingLogger();

        // Act
        var result = WindowsCdRomInterop.ParseDisc(toc, firstSessionLeadOutLba: DataTrackStart + 1, logger);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Tracks[9].EndFrame.Should().Be(DataTrackStart - WindowsCdRomInterop.SessionGapFrames);
        logger.Entries.Should().Contain(e => e.Level == LogLevel.Warning);
        logger.Entries.Should().Contain(e => e.Message.Contains("session gap rule"));
    }

    [Fact]
    public void ParseDisc_ShouldFail_WhenSessionGapRuleGivesEndBeforeTrackStart()
    {
        // Arrange: data track 3 starts only 5,000 frames after audio track 2.
        var toc = new TocBuilder()
            .AddTrack(1, 0)
            .AddTrack(2, 10000)
            .AddDataTrack(3, 15000)
            .AddLeadOut(30000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseDisc(toc, firstSessionLeadOutLba: null, new RecordingLogger());

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadTocError);
        result.Error!.Value.Message.Should().Contain("track 2");
    }

    [Fact]
    public void ParseDisc_ShouldFailWithNoAudioTracks_WhenDiscHasOnlyDataTracks()
    {
        // Arrange: a CD-ROM (data only)
        var toc = new TocBuilder()
            .AddDataTrack(1, 0)
            .AddLeadOut(60000)
            .Build();

        // Act
        var result = WindowsCdRomInterop.ParseDisc(toc, firstSessionLeadOutLba: null, new RecordingLogger());

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.NoAudioTracks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParseDisc_ShouldEndDataTrackAtSecondTrack_WhenDiscIsMixedMode(bool hasFullToc)
    {
        // Arrange: track 1 is data, tracks 2..3 are audio, all in one session.
        var toc = new TocBuilder()
            .AddDataTrack(1, 0)
            .AddTrack(2, 20000)
            .AddTrack(3, 40000)
            .AddLeadOut(60000)
            .Build();
        int? firstSessionLeadOut = hasFullToc ? 60000 : null;
        var logger = new RecordingLogger();

        // Act
        var result = WindowsCdRomInterop.ParseDisc(toc, firstSessionLeadOut, logger);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var disc = result.Value;
        disc.Tracks[0].IsDataTrack.Should().BeTrue();
        disc.Tracks[0].EndFrame.Should().Be(20000, "no session gap follows a leading data track");
        disc.Tracks[1].EndFrame.Should().Be(40000);
        disc.Tracks[2].EndFrame.Should().Be(60000);
        disc.Tracks.Skip(1).Should().OnlyContain(t => t.Type == TrackType.Audio);
        disc.AudioLeadOutFrame.Should().Be(60000);
        disc.HasDataTracks.Should().BeTrue();
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public void ParseFirstSessionLeadOut_ShouldReturnSessionOneLeadOut_WhenTocHasTwoSessions()
    {
        // Arrange: session 2's descriptors come first to prove the lowest session is chosen.
        var fullToc = new FullTocBuilder()
            .AddSessionLeadOut(2, DiscLeadOut)
            .AddTrackPoint(2, 11, DataTrackStart, FullTocBuilder.DataControl)
            .AddFirstTrackPoint(1, 1)
            .AddLastTrackPoint(1, 10)
            .AddSessionLeadOut(1, FirstSessionLeadOut)
            .AddTrackPoint(1, 1, 0)
            .Build();

        // Act
        int? leadOut = WindowsCdRomInterop.ParseFirstSessionLeadOut(fullToc);

        // Assert
        leadOut.Should().Be(FirstSessionLeadOut);
    }

    [Fact]
    public void ParseFirstSessionLeadOut_ShouldReturnLeadOut_WhenTocIsTheRealisticCdExtraLayout()
    {
        // Act
        int? leadOut = WindowsCdRomInterop.ParseFirstSessionLeadOut(BuildCdExtraFullToc());

        // Assert
        leadOut.Should().Be(FirstSessionLeadOut);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x00, 0x02, 0x01 })]
    [InlineData(new byte[] { 0x00, 0x02, 0x01, 0x01 })]
    public void ParseFirstSessionLeadOut_ShouldReturnNull_WhenBufferHasNoDescriptors(byte[] fullToc)
    {
        // Act
        int? leadOut = WindowsCdRomInterop.ParseFirstSessionLeadOut(fullToc);

        // Assert
        leadOut.Should().BeNull();
    }

    [Fact]
    public void ParseFirstSessionLeadOut_ShouldReturnNull_WhenDescriptorIsTruncated()
    {
        // Arrange: drop the last byte of the only (A2) descriptor.
        var fullToc = new FullTocBuilder().AddSessionLeadOut(1, FirstSessionLeadOut).Build();
        var truncated = fullToc.AsSpan(0, fullToc.Length - 1).ToArray();

        // Act
        int? leadOut = WindowsCdRomInterop.ParseFirstSessionLeadOut(truncated);

        // Assert
        leadOut.Should().BeNull();
    }

    [Fact]
    public void ParseFirstSessionLeadOut_ShouldReturnNull_WhenHeaderLengthExcludesDescriptor()
    {
        // Arrange: the header declares no descriptors even though the buffer holds one.
        var fullToc = new FullTocBuilder().AddSessionLeadOut(1, FirstSessionLeadOut).Build();
        fullToc[0] = 0x00;
        fullToc[1] = 0x02;

        // Act
        int? leadOut = WindowsCdRomInterop.ParseFirstSessionLeadOut(fullToc);

        // Assert
        leadOut.Should().BeNull();
    }

    [Fact]
    public void ParseFirstSessionLeadOut_ShouldIgnoreDescriptor_WhenAdrIsNotOne()
    {
        // Arrange
        var fullToc = new FullTocBuilder()
            .AddSessionLeadOut(1, 123456, adr: 5)
            .Build();

        // Act
        int? leadOut = WindowsCdRomInterop.ParseFirstSessionLeadOut(fullToc);

        // Assert
        leadOut.Should().BeNull();
    }

    [Fact]
    public void ParseFirstSessionLeadOut_ShouldIgnoreDescriptor_WhenMsfIsInvalid()
    {
        // Arrange: seconds = 60 is not a valid MSF address.
        var fullToc = new FullTocBuilder()
            .AddDescriptor(1, 0xA2, FullTocBuilder.AudioControl, new byte[] { 44, 60, 0 })
            .Build();

        // Act
        int? leadOut = WindowsCdRomInterop.ParseFirstSessionLeadOut(fullToc);

        // Assert
        leadOut.Should().BeNull();
    }
}
