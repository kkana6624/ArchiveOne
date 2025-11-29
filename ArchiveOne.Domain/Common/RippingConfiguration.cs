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
}
