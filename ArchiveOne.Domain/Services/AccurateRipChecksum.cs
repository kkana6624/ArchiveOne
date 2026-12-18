using System.Buffers.Binary;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Domain.Services;

/// <summary>
/// Computes the AccurateRip v1 and v2 checksums of one track incrementally, in a single pass,
/// from little-endian 16-bit stereo PCM fed in chunks.
/// </summary>
/// <remarks>
/// <para>
/// Written from the formulas of ADR 003 section 1.1 / 1.2. References: Spoon (author of
/// AccurateRip), "AccurateRip CRC Calculation", dBpoweramp forum thread 20641, post #1 (v1 and
/// the CheckFrom / CheckTo range) and post #2 (v2).
/// </para>
/// <para>
/// A sample is the 4 bytes of one stereo frame read as a little-endian <c>uint32</c> (left in the
/// low 16 bits). The multiplier <c>m</c> is the 1-based position of the sample in the track and
/// keeps counting through the excluded ranges. For each sample with <c>from &lt;= m &lt;= to</c>,
/// <c>p = (uint64)sample * m</c>; v1 adds the low 32 bits of <c>p</c> and v2 adds the high and the
/// low 32 bits, both modulo 2^32.
/// </para>
/// <para>
/// <c>from</c> is <see cref="FirstTrackCheckFromSample"/> for the first audio track (the first
/// 2939 samples are excluded) and 1 otherwise; <c>to</c> is
/// <c>N - </c><see cref="LastTrackExcludedSamples"/> for the last audio track (the last 2940
/// samples are excluded) and N otherwise. A single-track disc applies both.
/// </para>
/// </remarks>
public sealed class AccurateRipChecksum
{
    /// <summary>
    /// The sectors skipped at each edge of the disc's audio: 5 sectors (ADR 003 section 1.2;
    /// Spoon, forum thread 20641 post #1: <c>5*588</c>).
    /// </summary>
    private const int EdgeSectors = 5;

    /// <summary>
    /// The first multiplier included in the first audio track: 5 x 588 = 2940, so samples
    /// m = 1..2939 are excluded (<c>m &gt;= CheckFrom</c>, ADR 003 section 1.2).
    /// </summary>
    public const int FirstTrackCheckFromSample = EdgeSectors * CdAudio.SamplesPerSector;

    /// <summary>
    /// The samples excluded at the end of the last audio track: 5 x 588 = 2940, so only
    /// m &lt;= N - 2940 is included (<c>m &lt;= CheckTo</c>, ADR 003 section 1.2).
    /// </summary>
    public const int LastTrackExcludedSamples = EdgeSectors * CdAudio.SamplesPerSector;

    private readonly long _checkFrom;
    private readonly long _checkTo;
    private uint _v1;
    private uint _v2;

    private AccurateRipChecksum(long totalSamples, long checkFrom, long checkTo)
    {
        TotalSamples = totalSamples;
        _checkFrom = checkFrom;
        _checkTo = checkTo;
    }

    /// <summary>
    /// Gets the number of samples (stereo frames) of the track.
    /// </summary>
    public long TotalSamples { get; }

    /// <summary>
    /// Gets the number of samples fed so far.
    /// </summary>
    public long SamplesProcessed { get; private set; }

    /// <summary>
    /// Gets a value indicating whether exactly <see cref="TotalSamples"/> samples have been fed.
    /// </summary>
    public bool IsComplete => SamplesProcessed == TotalSamples;

    /// <summary>
    /// Creates a calculator for one track.
    /// </summary>
    /// <param name="totalSamples">The track length in samples (stereo frames); must be positive.</param>
    /// <param name="isFirstAudioTrack">Whether the track is the disc's first audio track.</param>
    /// <param name="isLastAudioTrack">Whether the track is the disc's last audio track.</param>
    /// <returns>The calculator, or an InvalidOperation error for a non-positive length.</returns>
    public static Result<AccurateRipChecksum> Create(long totalSamples, bool isFirstAudioTrack, bool isLastAudioTrack)
    {
        if (totalSamples <= 0)
        {
            return new Error(ErrorCodes.InvalidOperation,
                $"Track sample count must be positive, but was {totalSamples}.");
        }

        long checkFrom = isFirstAudioTrack ? FirstTrackCheckFromSample : 1;
        long checkTo = isLastAudioTrack ? totalSamples - LastTrackExcludedSamples : totalSamples;

        return new AccurateRipChecksum(totalSamples, checkFrom, checkTo);
    }

    /// <summary>
    /// Feeds the next PCM bytes of the track. The length must be a multiple of 4 (whole stereo
    /// samples) but need not be a multiple of a sector. On failure nothing is consumed.
    /// </summary>
    /// <param name="pcm">Little-endian 16-bit stereo PCM.</param>
    /// <returns>Success, or an InvalidOperation error for a partial sample or more than
    /// <see cref="TotalSamples"/> samples in total.</returns>
    public Result Append(ReadOnlySpan<byte> pcm)
    {
        if (pcm.Length % CdAudio.BytesPerSample != 0)
        {
            return new Error(ErrorCodes.InvalidOperation,
                $"PCM chunk of {pcm.Length} bytes is not a whole number of {CdAudio.BytesPerSample}-byte samples.");
        }

        long samples = pcm.Length / CdAudio.BytesPerSample;
        if (samples > TotalSamples - SamplesProcessed)
        {
            return new Error(ErrorCodes.InvalidOperation,
                $"PCM chunk of {samples} samples exceeds the track length ({SamplesProcessed} of {TotalSamples} samples already fed).");
        }

        uint v1 = _v1;
        uint v2 = _v2;
        long m = SamplesProcessed; // 1-based position of the next sample is m + 1

        for (int offset = 0; offset < pcm.Length; offset += CdAudio.BytesPerSample)
        {
            m++;
            if (m < _checkFrom || m > _checkTo)
            {
                continue;
            }

            uint sample = BinaryPrimitives.ReadUInt32LittleEndian(pcm.Slice(offset, CdAudio.BytesPerSample));
            ulong product = (ulong)sample * (ulong)m;
            uint low = (uint)product;
            uint high = (uint)(product >> 32);

            unchecked
            {
                v1 += low;
                v2 += high + low;
            }
        }

        _v1 = v1;
        _v2 = v2;
        SamplesProcessed = m;
        return Result.Success();
    }

    /// <summary>
    /// Returns the final checksums once exactly <see cref="TotalSamples"/> samples have been fed.
    /// </summary>
    /// <returns>The v1 and v2 checksums, or an InvalidOperation error while the track is incomplete.</returns>
    public Result<AccurateRipTrackChecksum> GetResult()
    {
        if (!IsComplete)
        {
            return new Error(ErrorCodes.InvalidOperation,
                $"Checksum is incomplete: {SamplesProcessed} of {TotalSamples} samples fed.");
        }

        return new AccurateRipTrackChecksum(_v1, _v2);
    }
}
