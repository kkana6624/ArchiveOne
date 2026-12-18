using ArchiveOne.Domain.Common;

namespace ArchiveOne.Domain.Entities;

/// <summary>
/// A drive's read offset in samples, using the AccurateRip / EAC sign convention: <c>+N</c> means
/// the drive returns data N samples early, so output sample <c>p</c> is taken from disc sample
/// <c>p + N</c> (ADR 003 section 2.1).
/// </summary>
/// <remarks>
/// The range is ±2939 samples inclusive: the same range CUETools searches for offsets
/// (ADR 003 section 2.2, [S4] AccurateRip.cs line 1358), just under five sectors
/// (5 × 588 = 2940). Zero filling then covers at most |offset| samples at each end of the
/// disc, which stays inside the AccurateRip exclusion window (2939 samples at the start, 2940
/// at the end; ADR 003 sections 1.2 and 3.3). <see cref="OffsetReadContext"/> applies the same
/// rule. A drive whose offset is not set has no <see cref="ReadOffset"/> at all
/// (<c>null</c>), which is distinct from an offset of 0.
/// </remarks>
public readonly record struct ReadOffset
{
    /// <summary>The smallest accepted offset, in samples.</summary>
    public const int MinSamples = -2939;

    /// <summary>The largest accepted offset, in samples.</summary>
    public const int MaxSamples = 2939;

    private ReadOffset(int samples) => Samples = samples;

    /// <summary>Gets the offset in samples (AccurateRip / EAC sign).</summary>
    public int Samples { get; }

    /// <summary>Creates a read offset, rejecting values outside ±2939.</summary>
    /// <param name="samples">The offset in samples.</param>
    /// <returns>The offset, or <see cref="ErrorCodes.InvalidReadOffset"/>.</returns>
    public static Result<ReadOffset> Create(int samples) =>
        samples is < MinSamples or > MaxSamples
            ? Result<ReadOffset>.Failure(new Error(ErrorCodes.InvalidReadOffset,
                $"The read offset must be between {MinSamples} and {MaxSamples} samples, but was {samples}."))
            : Result<ReadOffset>.Success(new ReadOffset(samples));
}
