using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Interface for CD drive operations.
/// This abstraction allows for hardware-independent testing.
/// </summary>
public interface ICdDrive : IDisposable
{
    /// <summary>
    /// Gets the drive letter (e.g., "D:").
    /// </summary>
    string DriveLetter { get; }

    /// <summary>
    /// Checks if a disc is present in the drive.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if a disc is present, false otherwise.</returns>
    Task<bool> IsDiscPresentAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the Table of Contents (TOC) from the disc.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the Disc information or an error.</returns>
    Task<Result<Disc>> ReadTocAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads raw audio data from CD sectors.
    /// </summary>
    /// <param name="startSector">Starting sector number (frame number).</param>
    /// <param name="sectorCount">Number of sectors to read.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the raw audio data (2352 bytes per sector) or an error.</returns>
    Task<Result<byte[]>> ReadSectorsAsync(int startSector, int sectorCount, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks if the drive supports C2 error detection.
    /// C2 error detection provides hardware-level error information during reading.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if C2 error detection is supported, false otherwise.</returns>
    Task<bool> SupportsC2Async(CancellationToken cancellationToken = default);
}
