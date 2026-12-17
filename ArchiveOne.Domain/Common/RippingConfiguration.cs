namespace ArchiveOne.Domain.Common;

/// <summary>
/// Configuration for the ripping process.
/// </summary>
public sealed record RippingConfiguration
{
    /// <summary>
    /// Number of sectors to read in a single bulk operation.
    /// Default: 26 (EAC-compatible).
    /// </summary>
    public int BulkSectorCount { get; init; } = 26;

    /// <summary>
    /// Number of sectors to read in fallback mode.
    /// Default: 10.
    /// </summary>
    public int FallbackSectorCount { get; init; } = 10;

    /// <summary>
    /// Maximum number of retries for a failed read.
    /// Default: 10.
    /// </summary>
    public int MaxRetries { get; init; } = 10;

    /// <summary>
    /// Delay between retries in milliseconds.
    /// Default: 100.
    /// </summary>
    public int RetryDelayMs { get; init; } = 100;

    /// <summary>
    /// Number of identical reads required before a chunk is accepted (secure ripping).
    /// The chunk is read this many times first; if no content reaches this number of identical
    /// copies, up to <see cref="MaxRetries"/> additional reads are made.
    /// Must be at least 2. Default: 2.
    /// </summary>
    public int RequiredMatches { get; init; } = 2;

    /// <summary>
    /// Whether to read a far-away dummy sector before each re-read so that the drive's
    /// read cache cannot return the previous result instead of reading the disc again.
    /// Increases read I/O. Default: true.
    /// </summary>
    public bool CacheDefeatEnabled { get; init; } = true;

    /// <summary>
    /// Distance in sectors between the chunk being verified and the dummy cache-defeat read.
    /// Should exceed the drive cache size (in sectors). Default: 10000 (about 2 minutes 13 seconds of audio).
    /// </summary>
    public int CacheDefeatDistanceSectors { get; init; } = 10000;

    /// <summary>
    /// Number of sectors read by each cache-defeat dummy read.
    /// Default: 1.
    /// </summary>
    public int CacheDefeatSectorCount { get; init; } = 1;
}
