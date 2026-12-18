namespace ArchiveOne.Domain.Entities;

/// <summary>
/// One chunk of an AccurateRip dBAR file: a 13-byte header (u8 track count, u32 disc ID 1,
/// u32 disc ID 2, u32 CDDB ID) followed by one entry per track.
/// </summary>
/// <remarks>
/// See ADR 003 section 1.6. A file holds one chunk per pressing / submission group; v2 values
/// are stored as if they were another pressing.
/// </remarks>
public sealed record AccurateRipChunk
{
    /// <summary>
    /// Gets the number of track entries declared by the header.
    /// </summary>
    public required int TrackCount { get; init; }

    /// <summary>
    /// Gets the AccurateRip disc ID 1 of the chunk header.
    /// </summary>
    public required uint Id1 { get; init; }

    /// <summary>
    /// Gets the AccurateRip disc ID 2 of the chunk header.
    /// </summary>
    public required uint Id2 { get; init; }

    /// <summary>
    /// Gets the CDDB (FreeDB) disc ID of the chunk header.
    /// </summary>
    public required uint CddbId { get; init; }

    /// <summary>
    /// Gets the track entries, in audio track order.
    /// </summary>
    public required IReadOnlyList<AccurateRipTrackEntry> Tracks { get; init; }

    /// <summary>
    /// Gets a value indicating whether the header identifies the given disc
    /// (track count, ID 1, ID 2 and CDDB ID all equal).
    /// </summary>
    public bool Identifies(AccurateRipDiscId discId) =>
        TrackCount == discId.AudioTrackCount
        && Id1 == discId.Id1
        && Id2 == discId.Id2
        && CddbId == discId.CddbId;
}
