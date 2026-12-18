using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.DTOs;

/// <summary>
/// The AccurateRip outcome of one ripped track (ADR 003 section 4.1).
/// </summary>
public enum AccurateRipVerdict
{
    /// <summary>The track was not compared with the database; see <see cref="TrackVerificationReport.Reason"/>.</summary>
    NotVerified = 0,

    /// <summary>The v1 or v2 checksum equals a database entry.</summary>
    Match = 1,

    /// <summary>The database has entries for the track, but none equals the checksums. The file is still saved (decision 4).</summary>
    Mismatch = 2
}

/// <summary>
/// Why a track was not compared with the AccurateRip database.
/// </summary>
public enum AccurateRipNotVerifiedReason
{
    /// <summary>The drive's read offset is not set; no lookup is made (ADR 003 section 2.3).</summary>
    OffsetNotSet = 1,

    /// <summary>Lookups are turned off (ADR 003 decision 1).</summary>
    LookupDisabled = 2,

    /// <summary>
    /// The disc is not in the database, or the database has no usable entry for this track
    /// (<see cref="AccurateRipTrackStatus.NotPresent"/>).
    /// </summary>
    NotInDatabase = 3,

    /// <summary>The lookup failed (network, server or response error); the rip continued.</summary>
    LookupFailed = 4,

    /// <summary>The disc layout cannot be verified: the first track is a data track (ADR 003 decision 5).</summary>
    UnsupportedDisc = 5,

    /// <summary>The disc layout was not given, so no checksum was computed.</summary>
    NoDiscInfo = 6
}

/// <summary>
/// The verification report of one ripped track.
/// </summary>
public sealed record TrackVerificationReport
{
    /// <summary>Gets the TOC track number.</summary>
    public required int TrackNumber { get; init; }

    /// <summary>Gets the verdict.</summary>
    public required AccurateRipVerdict Verdict { get; init; }

    /// <summary>Gets the reason when <see cref="Verdict"/> is NotVerified; otherwise null.</summary>
    public AccurateRipNotVerifiedReason? Reason { get; init; }

    /// <summary>
    /// Gets the confidence: for Match, that of the matching entry; for Mismatch, the highest
    /// present for the track; otherwise 0.
    /// </summary>
    public int Confidence { get; init; }

    /// <summary>Gets the algorithm that matched, or null unless <see cref="Verdict"/> is Match.</summary>
    public AccurateRipChecksumVersion? MatchedVersion { get; init; }

    /// <summary>Gets the v1 and v2 checksums computed from the ripped PCM, or null when none was computed.</summary>
    public AccurateRipTrackChecksum? Computed { get; init; }

    /// <summary>Gets the samples zero-filled outside the readable bounds (ADR 003 section 3.3).</summary>
    public int ZeroFilledSamples { get; init; }
}

/// <summary>
/// The result of a successful rip: one verification report per ripped track, in rip order.
/// </summary>
/// <param name="Tracks">The per-track reports.</param>
public sealed record RipDiscReport(IReadOnlyList<TrackVerificationReport> Tracks)
{
    /// <summary>Gets the number of tracks that match the database.</summary>
    public int MatchCount => Tracks.Count(t => t.Verdict == AccurateRipVerdict.Match);

    /// <summary>Gets the number of tracks that do not match the database.</summary>
    public int MismatchCount => Tracks.Count(t => t.Verdict == AccurateRipVerdict.Mismatch);

    /// <summary>Gets the number of tracks that were not verified.</summary>
    public int NotVerifiedCount => Tracks.Count(t => t.Verdict == AccurateRipVerdict.NotVerified);
}
