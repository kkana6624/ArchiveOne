using ArchiveOne.Domain.Common;

namespace ArchiveOne.Domain.Entities;

/// <summary>
/// The physical sectors to read for one track under a read offset, and how to slice them
/// into the track's audio (ADR 003 sections 3.1 to 3.3).
/// </summary>
/// <remarks>
/// The disc is treated as one sample sequence: output sample s of the track is disc sample
/// <c>StartLba * 588 + s + offset</c>. The shifted sectors
/// [<see cref="FirstSector"/>, <see cref="EndSector"/>) are concatenated, the first
/// <see cref="SkipBytes"/> bytes are dropped and exactly <see cref="OutputBytes"/> bytes are
/// kept. Only [<see cref="ReadStartSector"/>, <see cref="ReadEndSector"/>) is read from the
/// drive; the sectors outside the readable bounds are never read and stand for zeros.
/// </remarks>
public readonly record struct TrackReadPlan
{
    /// <summary>The first sector of the shifted range (may be below the readable bounds).</summary>
    public int FirstSector { get; init; }

    /// <summary>The exclusive end sector of the shifted range (may be past the readable bounds).</summary>
    public int EndSector { get; init; }

    /// <summary>The first sector actually read from the drive.</summary>
    public int ReadStartSector { get; init; }

    /// <summary>The exclusive end of the sectors actually read; equal to the start when nothing is read.</summary>
    public int ReadEndSector { get; init; }

    /// <summary>The bytes dropped from the start of the first sector: floorMod(startSample, 588) x 4.</summary>
    public int SkipBytes { get; init; }

    /// <summary>The track length in bytes, (EndLba - StartLba) x 2352: the TOC length, unchanged by the offset.</summary>
    public long OutputBytes { get; init; }

    /// <summary>Output samples at the start of the track that lie before the readable bounds and are zero.</summary>
    public int LeadingZeroSamples { get; init; }

    /// <summary>Output samples at the end of the track that lie past the readable bounds and are zero.</summary>
    public int TrailingZeroSamples { get; init; }

    /// <summary>All zero-filled output samples of the track.</summary>
    public int ZeroFilledSamples => LeadingZeroSamples + TrailingZeroSamples;

    /// <summary>
    /// Computes the plan of an audio track. The track must lie inside the readable bounds
    /// of the context.
    /// </summary>
    public static Result<TrackReadPlan> Create(Track track, OffsetReadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (track.StartFrame < context.LowerBoundLba || track.EndFrame > context.UpperBoundLba)
        {
            return Result<TrackReadPlan>.Failure(new Error(ErrorCodes.InvalidOperation,
                $"Track {track.Number} [{track.StartFrame}, {track.EndFrame}) lies outside the readable bounds " +
                $"[{context.LowerBoundLba}, {context.UpperBoundLba})"));
        }

        const int samplesPerSector = CdAudio.SamplesPerSector;
        long offset = context.ReadOffsetSamples;

        // Half-open sample range on the disc (long: an unbounded upper bound times 588 overflows int)
        long startSample = (long)track.StartFrame * samplesPerSector + offset;
        long endSample = (long)track.EndFrame * samplesPerSector + offset;

        int firstSector = (int)FloorDiv(startSample, samplesPerSector);
        int endSector = (int)CeilDiv(endSample, samplesPerSector); // lastSector + 1
        int skipBytes = (int)(startSample - (long)firstSector * samplesPerSector) * CdAudio.BytesPerSample;

        int readStart = Math.Max(firstSector, context.LowerBoundLba);
        int readEnd = Math.Max(readStart, Math.Min(endSector, context.UpperBoundLba));

        long trackSamples = endSample - startSample;
        long lowerSample = (long)context.LowerBoundLba * samplesPerSector;
        long upperSample = (long)context.UpperBoundLba * samplesPerSector;
        long leading = Math.Clamp(lowerSample - startSample, 0, trackSamples);
        long trailing = Math.Clamp(endSample - upperSample, 0, trackSamples - leading);

        return new TrackReadPlan
        {
            FirstSector = firstSector,
            EndSector = endSector,
            ReadStartSector = readStart,
            ReadEndSector = readEnd,
            SkipBytes = skipBytes,
            OutputBytes = trackSamples * CdAudio.BytesPerSample,
            LeadingZeroSamples = (int)leading,
            TrailingZeroSamples = (int)trailing,
        };
    }

    private static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    private static long CeilDiv(long a, long b) => -FloorDiv(-a, b);
}
