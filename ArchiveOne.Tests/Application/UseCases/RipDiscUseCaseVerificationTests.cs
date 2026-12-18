using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.UseCases;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;
using ArchiveOne.Tests.Domain.Services;

namespace ArchiveOne.Tests.Application.UseCases;

/// <summary>
/// Tests for the AccurateRip verification of RipDiscUseCase (ADR 003 section 4 and the
/// decisions): one lookup per rip, verdicts per track, and the files are always committed.
/// Only fake clients are used; nothing reaches the network.
/// </summary>
public sealed class RipDiscUseCaseVerificationTests
{
    private const string OutputDir = "/tmp/verify";
    private static readonly CdDriveInfo DriveInfo = new("D:", "Test Drive");
    private static readonly ReadOffset Zero = ReadOffset.Create(0).Value;

    // Two audio tracks of 100 sectors, numbered 3 and 4 to show that matching uses the
    // audio ordinal and not the TOC track number.
    private static readonly Disc TwoTrackDisc = Disc.Create(new[]
    {
        Track.Create(3, 0, 100).Value,
        Track.Create(4, 100, 200).Value,
    }).Value;

    private readonly ICdDriveFactory _driveFactory = Substitute.For<ICdDriveFactory>();
    private readonly IEncoderFactory _encoderFactory = Substitute.For<IEncoderFactory>();
    private readonly IFileStorageService _storage = Substitute.For<IFileStorageService>();
    private readonly IAccurateRipClient _client = Substitute.For<IAccurateRipClient>();
    private readonly ICdDrive _drive = Substitute.For<ICdDrive>();

    public RipDiscUseCaseVerificationTests()
    {
        _driveFactory.Create(Arg.Any<CdDriveInfo>()).Returns(_drive);
        _drive.SupportsC2Async(Arg.Any<CancellationToken>()).Returns(false);
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(x => Result<byte[]>.Success(Sectors(x.ArgAt<int>(0), x.ArgAt<int>(1))));

        var stream = Substitute.For<IEncoderStream>();
        stream.WriteAsync(Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<IProgress<EncodingProgress>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        stream.CompleteAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
        var encoder = Substitute.For<IEncoder>();
        encoder.EncoderName.Returns("WAV");
        encoder.BeginStreamAsync(Arg.Any<string>(), Arg.Any<AudioFormat>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Result<IEncoderStream>.Success(stream));
        _encoderFactory.Create(Arg.Any<EncoderSettings>()).Returns(encoder);
    }

    [Fact]
    public async Task Match_ShouldReportConfidenceAndVersion_WithOneLookupPerRip()
    {
        var (first, last) = (Checksum(0, 100, true, false), Checksum(100, 200, false, true));
        SetUpLookup(Found(TwoTrackDisc, (12, first.V2), (7, last.V1)));

        var report = await RipAsync(TwoTrackDisc, TwoTrackDisc.Tracks, Zero);

        report.Tracks.Should().HaveCount(2);
        report.Tracks[0].Should().BeEquivalentTo(new TrackVerificationReport
        {
            TrackNumber = 3, Verdict = AccurateRipVerdict.Match, Confidence = 12,
            MatchedVersion = AccurateRipChecksumVersion.V2, Computed = first, ZeroFilledSamples = 0
        });
        report.Tracks[1].Verdict.Should().Be(AccurateRipVerdict.Match);
        report.Tracks[1].Confidence.Should().Be(7);
        report.Tracks[1].MatchedVersion.Should().Be(AccurateRipChecksumVersion.V1);
        report.Tracks[1].Computed.Should().Be(last);
        report.MatchCount.Should().Be(2);
        await _client.Received(1).LookupAsync(Arg.Any<AccurateRipDiscId>(), Arg.Any<CancellationToken>());
        await _client.Received(1).LookupAsync(AccurateRipDiscIdCalculator.Calculate(TwoTrackDisc).Value, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Mismatch_ShouldReportHighestConfidence_AndStillCommitTheFile()
    {
        SetUpLookup(Found(TwoTrackDisc, (5, 0xDEADBEEFu), (9, 0xFEEDFACEu)));

        var report = await RipAsync(TwoTrackDisc, TwoTrackDisc.Tracks, Zero);

        report.Tracks.Should().OnlyContain(t => t.Verdict == AccurateRipVerdict.Mismatch && t.Reason == null);
        report.Tracks[0].Confidence.Should().Be(5);
        report.Tracks[1].Confidence.Should().Be(9);
        report.MismatchCount.Should().Be(2);
        await _storage.Received(1).MoveFileAsync(Arg.Any<string>(), Path.Combine(OutputDir, "Track03.wav"));
        await _storage.Received(1).MoveFileAsync(Arg.Any<string>(), Path.Combine(OutputDir, "Track04.wav"));
    }

    [Fact]
    public async Task PartialSelection_ShouldMatchByAudioOrdinal()
    {
        var last = Checksum(100, 200, false, true);
        SetUpLookup(Found(TwoTrackDisc, (3, 0x1u), (4, last.V2)));

        var report = await RipAsync(TwoTrackDisc, [TwoTrackDisc.Tracks[1]], Zero);

        report.Tracks.Should().ContainSingle();
        report.Tracks[0].TrackNumber.Should().Be(4);
        report.Tracks[0].Verdict.Should().Be(AccurateRipVerdict.Match);
        report.Tracks[0].Confidence.Should().Be(4);
        report.Tracks[0].Computed.Should().Be(last); // last-track exclusion applied
    }

    [Fact]
    public async Task NotInDatabase_ShouldBeNotVerified()
    {
        SetUpLookup(Result<AccurateRipLookup>.Success(AccurateRipLookup.NotInDatabase));

        var report = await RipAsync(TwoTrackDisc, TwoTrackDisc.Tracks, Zero);

        AssertAllNotVerified(report, AccurateRipNotVerifiedReason.NotInDatabase, withChecksum: true);
    }

    [Fact]
    public async Task TrackWithoutEntry_ShouldBeNotVerifiedNotInDatabase()
    {
        var first = Checksum(0, 100, true, false);
        SetUpLookup(Found(TwoTrackDisc, (2, first.V1), (0, 0u))); // CRC 0: no data for track 4

        var report = await RipAsync(TwoTrackDisc, TwoTrackDisc.Tracks, Zero);

        report.Tracks[0].Verdict.Should().Be(AccurateRipVerdict.Match);
        report.Tracks[1].Verdict.Should().Be(AccurateRipVerdict.NotVerified);
        report.Tracks[1].Reason.Should().Be(AccurateRipNotVerifiedReason.NotInDatabase);
    }

    [Fact]
    public async Task Disabled_ShouldBeNotVerified()
    {
        SetUpLookup(Result<AccurateRipLookup>.Success(AccurateRipLookup.Disabled));

        var report = await RipAsync(TwoTrackDisc, TwoTrackDisc.Tracks, Zero);

        AssertAllNotVerified(report, AccurateRipNotVerifiedReason.LookupDisabled, withChecksum: true);
    }

    [Fact]
    public async Task NoClient_ShouldBeNotVerifiedLookupDisabled()
    {
        var useCase = new RipDiscUseCase(_driveFactory, _encoderFactory, _storage,
            NullLogger<RipDiscUseCase>.Instance, NullLoggerFactory.Instance);

        var result = await useCase.ExecuteAsync(DriveInfo, TwoTrackDisc.Tracks, [new("WAV", ".wav")], OutputDir,
            null, CancellationToken.None, disc: TwoTrackDisc, readOffset: Zero);

        AssertAllNotVerified(result.Value, AccurateRipNotVerifiedReason.LookupDisabled, withChecksum: true);
    }

    [Fact]
    public async Task LookupFailure_ShouldContinueTheRip()
    {
        SetUpLookup(Result<AccurateRipLookup>.Failure(new Error(ErrorCodes.NetworkError, "offline")));

        var report = await RipAsync(TwoTrackDisc, TwoTrackDisc.Tracks, Zero);

        AssertAllNotVerified(report, AccurateRipNotVerifiedReason.LookupFailed, withChecksum: true);
        await _storage.Received(2).MoveFileAsync(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task OffsetNotSet_ShouldNotCallTheClient_ButStillComputeChecksums()
    {
        SetUpLookup(Result<AccurateRipLookup>.Success(AccurateRipLookup.NotInDatabase));

        var report = await RipAsync(TwoTrackDisc, TwoTrackDisc.Tracks, null);

        AssertAllNotVerified(report, AccurateRipNotVerifiedReason.OffsetNotSet, withChecksum: true);
        report.Tracks[0].Computed.Should().Be(Checksum(0, 100, true, false));
        await _client.DidNotReceiveWithAnyArgs().LookupAsync(default, default);
    }

    [Fact]
    public async Task MixedMode_ShouldBeUnsupported_WithoutLookup()
    {
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 0, 100, TrackType.Data).Value,
            Track.Create(2, 100, 200).Value,
        }).Value;

        var report = await RipAsync(disc, [disc.Tracks[1]], Zero);

        AssertAllNotVerified(report, AccurateRipNotVerifiedReason.UnsupportedDisc, withChecksum: true);
        await _client.DidNotReceiveWithAnyArgs().LookupAsync(default, default);
    }

    [Fact]
    public async Task NoDisc_ShouldBeNoDiscInfo_WithoutChecksumOrLookup()
    {
        var report = await RipAsync(null, TwoTrackDisc.Tracks, Zero);

        AssertAllNotVerified(report, AccurateRipNotVerifiedReason.NoDiscInfo, withChecksum: false);
        await _client.DidNotReceiveWithAnyArgs().LookupAsync(default, default);
    }

    [Fact]
    public async Task ZeroFilledSamples_ShouldBeReported_ForAnEdgeTrack()
    {
        SetUpLookup(Result<AccurateRipLookup>.Success(AccurateRipLookup.NotInDatabase));

        var report = await RipAsync(TwoTrackDisc, TwoTrackDisc.Tracks, ReadOffset.Create(6).Value);

        report.Tracks[0].ZeroFilledSamples.Should().Be(0);
        report.Tracks[1].ZeroFilledSamples.Should().Be(6);
    }

    [Fact]
    public async Task Cancellation_DuringLookup_ShouldReturnCancelled()
    {
        _client.LookupAsync(Arg.Any<AccurateRipDiscId>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        var result = await CreateUseCase().ExecuteAsync(DriveInfo, TwoTrackDisc.Tracks, [new("WAV", ".wav")],
            OutputDir, null, CancellationToken.None, disc: TwoTrackDisc, readOffset: Zero);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.OperationCancelled);
        await _storage.DidNotReceiveWithAnyArgs().MoveFileAsync(default!, default!);
    }

    [Fact]
    public async Task ReadFailure_ShouldStillFailTheRip()
    {
        SetUpLookup(Result<AccurateRipLookup>.Success(AccurateRipLookup.NotInDatabase));
        _drive.ReadSectorsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError, "bad sector")));

        var result = await CreateUseCase().ExecuteAsync(DriveInfo, TwoTrackDisc.Tracks, [new("WAV", ".wav")],
            OutputDir, null, CancellationToken.None, disc: TwoTrackDisc, readOffset: Zero);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.ReadError);
        await _storage.DidNotReceiveWithAnyArgs().MoveFileAsync(default!, default!);
    }

    private static void AssertAllNotVerified(RipDiscReport report, AccurateRipNotVerifiedReason reason, bool withChecksum)
    {
        report.Tracks.Should().NotBeEmpty();
        report.Tracks.Should().OnlyContain(t => t.Verdict == AccurateRipVerdict.NotVerified
            && t.Reason == reason && t.Confidence == 0 && t.MatchedVersion == null
            && (t.Computed != null) == withChecksum);
        report.NotVerifiedCount.Should().Be(report.Tracks.Count);
    }

    private RipDiscUseCase CreateUseCase() => new(_driveFactory, _encoderFactory, _storage,
        NullLogger<RipDiscUseCase>.Instance, NullLoggerFactory.Instance, accurateRipClient: _client);

    private async Task<RipDiscReport> RipAsync(Disc? disc, IEnumerable<Track> tracks, ReadOffset? offset)
    {
        var result = await CreateUseCase().ExecuteAsync(DriveInfo, tracks, [new("WAV", ".wav")], OutputDir,
            null, CancellationToken.None, disc: disc, readOffset: offset);
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        return result.Value;
    }

    private void SetUpLookup(Result<AccurateRipLookup> lookup) =>
        _client.LookupAsync(Arg.Any<AccurateRipDiscId>(), Arg.Any<CancellationToken>()).Returns(lookup);

    private static Result<AccurateRipLookup> Found(Disc disc, params (int Confidence, uint Crc)[] tracks)
    {
        var id = AccurateRipDiscIdCalculator.Calculate(disc).Value;
        var bytes = AccurateRipTestData.Response(AccurateRipTestData.Chunk(tracks.Length, id.Id1, id.Id2, id.CddbId,
            tracks.Select(t => (t.Confidence, t.Crc, 0u)).ToArray()));
        return AccurateRipLookup.Found(AccurateRipResponseParser.Parse(bytes).Value);
    }

    /// <summary>Deterministic, non-silent sector content: equal on every read of the same sector.</summary>
    private static byte[] Sectors(int start, int count)
    {
        var data = new byte[count * CdAudio.BytesPerRawSector];
        for (int i = 0; i < data.Length; i++)
        {
            long position = (long)start * CdAudio.BytesPerRawSector + i;
            data[i] = (byte)((position * 31 + (position >> 8)) & 0xFF);
        }
        return data;
    }

    private static AccurateRipTrackChecksum Checksum(int startLba, int endLba, bool first, bool last)
    {
        var checksum = AccurateRipChecksum.Create((long)(endLba - startLba) * CdAudio.SamplesPerSector, first, last).Value;
        checksum.Append(Sectors(startLba, endLba - startLba)).IsSuccess.Should().BeTrue();
        return checksum.GetResult().Value;
    }
}
