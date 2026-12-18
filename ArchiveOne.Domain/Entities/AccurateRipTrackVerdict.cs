namespace ArchiveOne.Domain.Entities;

/// <summary>
/// The AccurateRip verification result of one audio track.
/// </summary>
/// <remarks>
/// <see cref="Confidence"/> is the number of matching submissions in the database (capped at 200
/// by the database, see ADR 003 section 1.6):
/// <list type="bullet">
/// <item><see cref="AccurateRipTrackStatus.Match"/>: the confidence of the matching entry. When
/// several entries match, the one with the highest confidence is reported (the earliest on a tie).</item>
/// <item><see cref="AccurateRipTrackStatus.Mismatch"/>: the highest confidence present for the track.</item>
/// <item><see cref="AccurateRipTrackStatus.NotPresent"/>: 0.</item>
/// </list>
/// </remarks>
public readonly record struct AccurateRipTrackVerdict
{
    /// <summary>
    /// Gets the outcome of the comparison.
    /// </summary>
    public AccurateRipTrackStatus Status { get; init; }

    /// <summary>
    /// Gets the checksums computed from the ripped PCM.
    /// </summary>
    public AccurateRipTrackChecksum Computed { get; init; }

    /// <summary>
    /// Gets the confidence (number of matching submissions); see the remarks.
    /// </summary>
    public int Confidence { get; init; }

    /// <summary>
    /// Gets the algorithm that matched, or null unless <see cref="Status"/> is Match.
    /// </summary>
    public AccurateRipChecksumVersion? Version { get; init; }

    /// <summary>
    /// Gets the zero-based index of the matching chunk in the response, or null unless
    /// <see cref="Status"/> is Match.
    /// </summary>
    public int? ChunkIndex { get; init; }
}
