namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents the progress of an encoding operation.
/// </summary>
public readonly record struct EncodingProgress
{
    /// <summary>
    /// Name of the encoder (e.g., "WAV", "FLAC", "MP3").
    /// </summary>
    public required string EncoderName { get; init; }

    /// <summary>
    /// Number of bytes processed.
    /// </summary>
    public required long ProcessedBytes { get; init; }

    /// <summary>
    /// Total number of bytes to process.
    /// </summary>
    public required long TotalBytes { get; init; }

    /// <summary>
    /// Indicates whether encoding is complete.
    /// </summary>
    public required bool IsComplete { get; init; }

    /// <summary>
    /// Calculates the completion percentage.
    /// </summary>
    public double PercentComplete => TotalBytes > 0
        ? (double)ProcessedBytes / TotalBytes * 100.0
        : 0.0;
}
