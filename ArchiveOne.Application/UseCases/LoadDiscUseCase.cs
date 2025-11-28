using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.UseCases;

/// <summary>
/// Use case for loading disc information from a CD drive.
/// </summary>
public sealed class LoadDiscUseCase
{
    private readonly ICdDrive _drive;

    /// <summary>
    /// Initializes a new instance of the <see cref="LoadDiscUseCase"/> class.
    /// </summary>
    /// <param name="drive">The CD drive to use.</param>
    public LoadDiscUseCase(ICdDrive drive)
    {
        _drive = drive ?? throw new ArgumentNullException(nameof(drive));
    }

    /// <summary>
    /// Executes the use case to load disc information.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the Disc information or an error.</returns>
    public async Task<Result<Disc>> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        // Check if disc is present
        if (!await _drive.IsDiscPresentAsync(cancellationToken))
        {
            return Result<Disc>.Failure(
                new Error("NO_DISC", "No disc in drive")
            );
        }

        // Read the TOC
        return await _drive.ReadTocAsync(cancellationToken);
    }
}
