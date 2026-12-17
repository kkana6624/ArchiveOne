namespace ArchiveOne.Application.Services.RippingStrategies;

/// <summary>
/// Result of reading a chunk of sectors through a ripping strategy.
/// </summary>
/// <param name="Data">The verified audio data (2352 bytes per sector).</param>
/// <param name="RetryCount">Number of reads made beyond the initial verification reads.</param>
/// <param name="ErrorCount">Number of failed reads plus reads whose content did not match the accepted data.</param>
public sealed record ChunkReadResult(byte[] Data, int RetryCount, int ErrorCount);
