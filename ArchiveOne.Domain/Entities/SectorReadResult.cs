namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Result of a sector read operation with C2 error information.
/// </summary>
public readonly record struct SectorReadResult
{
    /// <summary>
    /// Raw audio data read from the CD (2352 bytes per sector).
    /// </summary>
    public required byte[] AudioData { get; init; }

    /// <summary>
    /// C2 error information for detected errors.
    /// </summary>
    public required C2ErrorInfo[] C2Errors { get; init; }

    /// <summary>
    /// Indicates whether any C2 errors were detected.
    /// </summary>
    public required bool HasErrors { get; init; }
}
