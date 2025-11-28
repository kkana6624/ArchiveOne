using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Service for detecting available CD drives on the system.
/// </summary>
public interface IDriveDetectionService
{
    /// <summary>
    /// Gets a list of available CD-ROM drives on the system (synchronous).
    /// </summary>
    /// <returns>A list of available CD drives.</returns>
    IReadOnlyList<CdDriveInfo> GetAvailableDrives();

    /// <summary>
    /// Gets a list of available CD-ROM drives on the system (asynchronous).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the list of drive information or an error.</returns>
    Task<Result<IReadOnlyList<CdDriveInfo>>> GetAvailableDrivesAsync(
        CancellationToken cancellationToken = default
    );
}
