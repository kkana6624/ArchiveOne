namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents the progress of a secure ripping operation.
/// </summary>
public readonly record struct RippingProgress
{
    /// <summary>
    /// Current sector being processed (relative to track start).
    /// </summary>
    public required int CurrentSector { get; init; }

    /// <summary>
    /// Total number of sectors to process.
    /// </summary>
    public required int TotalSectors { get; init; }

    /// <summary>
    /// Number of errors encountered during ripping.
    /// </summary>
    public required int ErrorCount { get; init; }

    /// <summary>
    /// Number of retry attempts made.
    /// </summary>
    public required int RetryCount { get; init; }

    /// <summary>
    /// Indicates whether the drive supports C2 error detection.
    /// </summary>
    public required bool C2Supported { get; init; }

    /// <summary>
    /// The ripping strategy being used.
    /// Currently always "Multiple-Read Verification" (C2 error pointer ripping is not implemented).
    /// </summary>
    public required string RippingStrategy { get; init; }

    /// <summary>
    /// Calculates the completion percentage.
    /// </summary>
    public double PercentComplete => TotalSectors > 0 
        ? (double)CurrentSector / TotalSectors * 100.0 
        : 0.0;
}
