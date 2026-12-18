namespace ArchiveOne.Domain.Entities;

/// <summary>
/// The outcome of comparing one track's checksums with the AccurateRip database response.
/// </summary>
public enum AccurateRipTrackStatus
{
    /// <summary>
    /// The database has no usable entry for the track: no chunk with this disc's IDs, or only
    /// entries whose CRC is 0 ("no data").
    /// </summary>
    NotPresent = 0,

    /// <summary>
    /// The v1 or v2 checksum equals the CRC of at least one entry.
    /// </summary>
    Match = 1,

    /// <summary>
    /// The database has entries for the track, but none equals the v1 or v2 checksum.
    /// </summary>
    Mismatch = 2
}
