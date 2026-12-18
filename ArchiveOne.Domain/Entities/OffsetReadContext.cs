using ArchiveOne.Domain.Common;

namespace ArchiveOne.Domain.Entities;

/// <summary>
/// The drive read offset and the readable sector bounds of a disc, used to compute the
/// physical sectors of an offset-corrected track read (ADR 003 sections 2.1, 3.1 and 3.3).
/// </summary>
/// <remarks>
/// LBAs use the same convention as <see cref="Track.StartFrame"/>: without the 150-frame
/// pregap, passed as is to <c>ICdDrive.ReadSectorsAsync</c>.
/// </remarks>
public sealed record OffsetReadContext
{
    /// <summary>
    /// The largest accepted |offset| in samples. Zero filling covers at most |offset| samples
    /// at each end of the disc, which stays inside the AccurateRip exclusion window (2939
    /// samples at the start, 2940 at the end; ADR 003 sections 1.2 and 3.3).
    /// </summary>
    public const int MaxReadOffsetSamples = 2939;

    /// <summary>
    /// The read offset in samples, with the AccurateRip/EAC sign: +N means output sample p
    /// comes from disc sample p + N (ADR 003 section 2.1).
    /// </summary>
    public int ReadOffsetSamples { get; }

    /// <summary>The first readable LBA (inclusive).</summary>
    public int LowerBoundLba { get; }

    /// <summary>The end of the readable LBAs (exclusive).</summary>
    public int UpperBoundLba { get; }

    /// <summary>
    /// Offset 0 without disc bounds: a track is read exactly over its TOC range, as before
    /// offset correction existed.
    /// </summary>
    public static OffsetReadContext None { get; } = new(0, 0, int.MaxValue);

    private OffsetReadContext(int readOffsetSamples, int lowerBoundLba, int upperBoundLba)
    {
        ReadOffsetSamples = readOffsetSamples;
        LowerBoundLba = lowerBoundLba;
        UpperBoundLba = upperBoundLba;
    }

    /// <summary>
    /// Creates a context, rejecting an offset outside ±<see cref="MaxReadOffsetSamples"/>
    /// and empty or negative bounds.
    /// </summary>
    public static Result<OffsetReadContext> Create(int readOffsetSamples, int lowerBoundLba, int upperBoundLba)
    {
        if (readOffsetSamples < -MaxReadOffsetSamples || readOffsetSamples > MaxReadOffsetSamples)
        {
            return Result<OffsetReadContext>.Failure(new Error(ErrorCodes.InvalidReadOffset,
                $"Read offset {readOffsetSamples} is outside the supported range of ±{MaxReadOffsetSamples} samples"));
        }

        if (lowerBoundLba < 0 || upperBoundLba <= lowerBoundLba)
        {
            return Result<OffsetReadContext>.Failure(new Error(ErrorCodes.InvalidOperation,
                $"Invalid readable bounds: [{lowerBoundLba}, {upperBoundLba})"));
        }

        return new OffsetReadContext(readOffsetSamples, lowerBoundLba, upperBoundLba);
    }

    /// <summary>
    /// Creates the context of a disc (ADR 003 section 3.3):
    /// the lower bound is LBA 0 when the first track is audio (so a hidden track before
    /// track 1 is real audio), or the start of the first audio track when the first track is
    /// data (Mixed Mode); the upper bound is <see cref="Disc.AudioLeadOutFrame"/>, which for
    /// a CD-Extra is the end of the first session.
    /// </summary>
    public static Result<OffsetReadContext> ForDisc(Disc disc, int readOffsetSamples)
    {
        var firstTrack = disc.Tracks.MinBy(t => t.StartFrame);
        int lower = firstTrack.IsAudioTrack
            ? 0
            : disc.Tracks.Where(t => t.IsAudioTrack).Min(t => t.StartFrame);

        return Create(readOffsetSamples, lower, disc.AudioLeadOutFrame);
    }
}
