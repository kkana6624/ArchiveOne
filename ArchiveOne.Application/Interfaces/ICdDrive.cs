using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Interface for CD drive operations.
/// This abstraction allows for hardware-independent testing.
/// </summary>
public interface ICdDrive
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
}
