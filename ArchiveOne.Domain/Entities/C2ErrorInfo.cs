namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Information about a C2 error detected during sector reading.
/// C2 errors indicate potential data corruption at the hardware level.
/// </summary>
public readonly record struct C2ErrorInfo
{
    /// <summary>
    /// Byte offset within the C2 error data where the error was detected.
    /// </summary>
    public required int ByteOffset { get; init; }

    /// <summary>
    /// Bit position within the byte (0-7) where the error was detected.
    /// </summary>
    public required int BitPosition { get; init; }
}
