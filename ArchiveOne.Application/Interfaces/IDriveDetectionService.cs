using ArchiveOne.Domain.Common;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Service for detecting available CD drives on the system.
/// </summary>
public interface IDriveDetectionService
{
    /// <summary>
    /// Gets a list of available CD-ROM drives on the system.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the list of drive letters or an error.</returns>
    Task<Result<IReadOnlyList<string>>> GetAvailableDrivesAsync(
        CancellationToken cancellationToken = default
    );
}
