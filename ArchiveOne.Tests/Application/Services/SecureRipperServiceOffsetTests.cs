using System.Buffers.Binary;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Tests.Application.Services;

/// <summary>
/// Tests for the read offset correction of SecureRipperService (ADR 003 sections 3.1 to 3.3).
/// The fake drive stores, in every 4-byte sample, its absolute disc sample index plus one, so
/// the output can be compared byte for byte with an array built independently of the service.
/// </summary>
public sealed class SecureRipperServiceOffsetTests
{
    private const int SamplesPerSector = 588;

    // Audio disc: track 1 [0, 1000), track 2 [1000, 2500), track 3 [2500, 4000), lead-out 4000.
    private static readonly Disc AudioDisc = Disc.Create(new[]
    {
        Track.Create(1, 0, 1000).Value,
        Track.Create(2, 1000, 2500).Value,
        Track.Create(3, 2500, 4000).Value,
    }).Value;

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(667)]
    [InlineData(-54)]
    [InlineData(-589)]
    [InlineData(588)]
    [InlineData(-1176)]
    [InlineData(1001)]
    [InlineData(2939)]
    [InlineData(-2939)]
    public async Task MiddleTrack_ShouldYieldDiscSamplesShiftedByOffset_ReadingIntoNeighbours(int offset)
    {
        var drive = new SampleIndexDrive(0, 4000);
        var context = OffsetReadContext.ForDisc(AudioDisc, offset).Value;
        var track = AudioDisc.Tracks[1];

        var audio = await ReadAllAsync(drive, track, context);

        audio.Should().Equal(Expected(track, offset, 0, 4000));
        drive.AssertAllRequestsWithin(0, 4000);
        if (offset < 0) drive.MinRequestedSector.Should().BeLessThan(track.StartFrame);
        if (offset > 0) drive.MaxRequestedSectorExclusive.Should().BeGreaterThan(track.EndFrame);
    }

    [Theory]
    [InlineData(-54)]
    [InlineData(-589)]
    [InlineData(-1176)]
    [InlineData(-2939)]
    public async Task FirstTrack_ShouldZeroFillHead_WithNegativeOffset(int offset)
    {
        var drive = new SampleIndexDrive(0, 4000);
        var context = OffsetReadContext.ForDisc(AudioDisc, offset).Value;
        var track = AudioDisc.Tracks[0];

        var audio = await ReadAllAsync(drive, track, context);

        var expected = Expected(track, offset, 0, 4000);
        audio.Should().Equal(expected);
        audio.AsSpan(0, -offset * 4).ToArray().Should().OnlyContain(b => b == 0);
        BinaryPrimitives.ReadInt32LittleEndian(audio.AsSpan(-offset * 4)).Should().Be(1); // disc sample 0
        drive.MinRequestedSector.Should().Be(0);
        TrackReadPlan.Create(track, context).Value.ZeroFilledSamples.Should().Be(-offset);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(667)]
    [InlineData(588)]
    [InlineData(2939)]
    public async Task LastTrack_ShouldZeroFillTail_BoundedByAudioLeadOut(int offset)
    {
        var drive = new SampleIndexDrive(0, 4000);
        var context = OffsetReadContext.ForDisc(AudioDisc, offset).Value;
        var track = AudioDisc.Tracks[2];

        var audio = await ReadAllAsync(drive, track, context);

        audio.Should().Equal(Expected(track, offset, 0, 4000));
        audio.AsSpan(audio.Length - offset * 4).ToArray().Should().OnlyContain(b => b == 0);
        drive.MaxRequestedSectorExclusive.Should().Be(4000);
        TrackReadPlan.Create(track, context).Value.ZeroFilledSamples.Should().Be(offset);
    }

    [Fact]
    public async Task HtoaDisc_ShouldReadRealAudioBeforeTrackOne_WithNegativeOffset()
    {
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 300, 1000).Value,
            Track.Create(2, 1000, 2500).Value,
        }).Value;
        var drive = new SampleIndexDrive(0, 2500);
        var context = OffsetReadContext.ForDisc(disc, -589).Value;

        var audio = await ReadAllAsync(drive, disc.Tracks[0], context);

        audio.Should().Equal(Expected(disc.Tracks[0], -589, 0, 2500));
        BinaryPrimitives.ReadInt32LittleEndian(audio).Should().Be(300 * SamplesPerSector - 589 + 1);
        drive.MinRequestedSector.Should().Be(298);
        TrackReadPlan.Create(disc.Tracks[0], context).Value.ZeroFilledSamples.Should().Be(0);
    }

    [Fact]
    public async Task MixedModeDisc_ShouldNotReadDataTrack_AndZeroFillHeadOfFirstAudioTrack()
    {
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 0, 1000, TrackType.Data).Value,
            Track.Create(2, 1000, 2500).Value,
            Track.Create(3, 2500, 4000).Value,
        }).Value;
        var drive = new SampleIndexDrive(1000, 4000);
        var context = OffsetReadContext.ForDisc(disc, -54).Value;

        var audio = await ReadAllAsync(drive, disc.Tracks[1], context);

        audio.Should().Equal(Expected(disc.Tracks[1], -54, 1000, 4000));
        audio.AsSpan(0, 54 * 4).ToArray().Should().OnlyContain(b => b == 0);
        drive.AssertAllRequestsWithin(1000, 4000);
        TrackReadPlan.Create(disc.Tracks[1], context).Value.ZeroFilledSamples.Should().Be(54);
    }

    [Fact]
    public async Task CdExtraDisc_ShouldNotReadPastAudioSession_AndZeroFillTailOfLastAudioTrack()
    {
        var disc = Disc.Create(new[]
        {
            Track.Create(1, 0, 1000).Value,
            Track.Create(2, 1000, 2000).Value,
            Track.Create(3, 13400, 20000, TrackType.Data).Value,
        }, audioLeadOutFrame: 2000).Value;
        var drive = new SampleIndexDrive(0, 2000);
        var context = OffsetReadContext.ForDisc(disc, 667).Value;

        var audio = await ReadAllAsync(drive, disc.Tracks[1], context);

        audio.Should().Equal(Expected(disc.Tracks[1], 667, 0, 2000));
        audio.AsSpan(audio.Length - 667 * 4).ToArray().Should().OnlyContain(b => b == 0);
        drive.AssertAllRequestsWithin(0, 2000);
        TrackReadPlan.Create(disc.Tracks[1], context).Value.ZeroFilledSamples.Should().Be(667);
    }

    [Fact]
    public async Task ZeroOffset_ShouldReadExactlyTheTocRange_InTheSameChunksAsBefore()
    {
        var drive = new SampleIndexDrive(0, 4000);
        var config = new RippingConfiguration { CacheDefeatEnabled = false, RetryDelayMs = 0 };
        var service = new SecureRipperService(drive, NullLogger<SecureRipperService>.Instance, config);
        var track = AudioDisc.Tracks[1];

        var chunks = new List<int>();
        var audio = new List<byte>();
        await foreach (var chunk in service.StreamTrackSecurelyAsync(track, OffsetReadContext.ForDisc(AudioDisc, 0).Value))
        {
            chunks.Add(chunk.Length);
            audio.AddRange(chunk.ToArray());
        }

        audio.Should().Equal(Expected(track, 0, 0, 4000));
        drive.MinRequestedSector.Should().Be(1000);
        drive.MaxRequestedSectorExclusive.Should().Be(2500);
        int bulk = config.BulkSectorCount;
        chunks.Should().OnlyContain(c => c == bulk * 2352 || c == (1500 % bulk) * 2352);
        chunks.Sum().Should().Be(1500 * 2352);
    }

    [Fact]
    public async Task Offset_ShouldStillReadEverySectorTwice()
    {
        var drive = new SampleIndexDrive(0, 4000);

        await ReadAllAsync(drive, AudioDisc.Tracks[1], OffsetReadContext.ForDisc(AudioDisc, 667).Value);

        // RequiredMatches = 2: every physical sector is read twice through the strategy
        drive.ReadCountPerSector.Keys.Should().BeEquivalentTo(Enumerable.Range(1001, 1501));
        drive.ReadCountPerSector.Values.Should().OnlyContain(n => n == 2);
    }

    [Fact]
    public async Task Track_ShouldBeRejected_WhenOutsideTheReadableBounds()
    {
        var drive = new SampleIndexDrive(0, 4000);
        var context = OffsetReadContext.Create(0, 1000, 4000).Value;

        Func<Task> read = () => ReadAllAsync(drive, AudioDisc.Tracks[0], context);

        (await read.Should().ThrowAsync<SecureRipException>())
            .Which.Error.Code.Should().Be(ErrorCodes.InvalidOperation);
        drive.ReadCountPerSector.Should().BeEmpty();
    }

    /// <summary>
    /// Builds the expected track bytes directly from the definition: output sample p is disc
    /// sample StartLba*588 + p + offset, or zero when that sample lies outside [lower, upper).
    /// </summary>
    private static byte[] Expected(Track track, int offset, int lowerLba, int upperLba)
    {
        long samples = (long)(track.EndFrame - track.StartFrame) * SamplesPerSector;
        var bytes = new byte[samples * 4];
        for (long p = 0; p < samples; p++)
        {
            long disc = (long)track.StartFrame * SamplesPerSector + p + offset;
            int value = disc >= (long)lowerLba * SamplesPerSector && disc < (long)upperLba * SamplesPerSector
                ? (int)(disc + 1)
                : 0;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((int)(p * 4)), value);
        }
        return bytes;
    }

    private static async Task<byte[]> ReadAllAsync(ICdDrive drive, Track track, OffsetReadContext context)
    {
        var service = new SecureRipperService(drive, NullLogger<SecureRipperService>.Instance,
            new RippingConfiguration { CacheDefeatEnabled = false, RetryDelayMs = 0 });
        var audio = new List<byte>();
        await foreach (var chunk in service.StreamTrackSecurelyAsync(track, context))
        {
            audio.AddRange(chunk.ToArray());
        }
        return audio.ToArray();
    }

    /// <summary>
    /// Drive whose sample at absolute disc index k holds the int32 value k + 1. It fails any
    /// read outside [readableStart, readableEnd) and records every requested sector.
    /// </summary>
    private sealed class SampleIndexDrive(int readableStart, int readableEnd) : ICdDrive
    {
        private readonly List<(int Start, int Count)> _requests = new();

        public Dictionary<int, int> ReadCountPerSector { get; } = new();

        public int MinRequestedSector => _requests.Min(r => r.Start);

        public int MaxRequestedSectorExclusive => _requests.Max(r => r.Start + r.Count);

        public string DriveLetter => "X:";

        public void AssertAllRequestsWithin(int start, int end)
        {
            _requests.Should().NotBeEmpty();
            _requests.Should().OnlyContain(r => r.Start >= start && r.Start + r.Count <= end && r.Count > 0);
        }

        public Task<bool> IsDiscPresentAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<Result<Disc>> ReadTocAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> SupportsC2Async(CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<Result<byte[]>> ReadSectorsAsync(int startSector, int sectorCount, CancellationToken cancellationToken = default)
        {
            _requests.Add((startSector, sectorCount));
            if (startSector < readableStart || startSector + sectorCount > readableEnd)
            {
                return Task.FromResult(Result<byte[]>.Failure(new Error(ErrorCodes.ReadError,
                    $"Out of range read: {startSector}+{sectorCount}")));
            }

            for (int s = startSector; s < startSector + sectorCount; s++)
            {
                ReadCountPerSector[s] = ReadCountPerSector.GetValueOrDefault(s) + 1;
            }

            var data = new byte[sectorCount * CdAudio.BytesPerRawSector];
            for (int i = 0; i < sectorCount * SamplesPerSector; i++)
            {
                long index = (long)startSector * SamplesPerSector + i;
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(i * 4), (int)(index + 1));
            }
            return Task.FromResult(Result<byte[]>.Success(data));
        }

        public void Dispose()
        {
        }
    }
}
