using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Interface for scanning and managing the music library.
/// </summary>
public interface ILibraryScanner
{
    /// <summary>
    /// Scans a directory for audio files and updates the database.
    /// </summary>
    /// <param name="directoryPath">The directory path to scan.</param>
    /// <param name="progress">Progress reporter for scan operation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing scan statistics.</returns>
    Task<Result<ScanStatistics>> ScanDirectoryAsync(
        string directoryPath,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a track record by ArchiveOne ID.
    /// </summary>
    /// <param name="archiveOneId">The ArchiveOne unique identifier.</param>
    /// <returns>A Result containing the track record, or an error if not found.</returns>
    Task<Result<TrackRecord>> FindByIdAsync(Guid archiveOneId);

    /// <summary>
    /// Finds a track record by file path.
    /// </summary>
    /// <param name="filePath">The file path.</param>
    /// <returns>A Result containing the track record, or an error if not found.</returns>
    Task<Result<TrackRecord>> FindByFilePathAsync(string filePath);

    /// <summary>
    /// Gets all track records in the database.
    /// </summary>
    /// <returns>A list of all track records.</returns>
    Task<IReadOnlyList<TrackRecord>> GetAllTracksAsync();

    /// <summary>
    /// Verifies and updates file paths for tracks that have been moved.
    /// </summary>
    /// <param name="progress">Progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the number of updated paths.</returns>
    Task<Result<int>> VerifyAndUpdatePathsAsync(
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Represents scan progress information.
/// </summary>
public sealed record ScanProgress
{
    public int FilesScanned { get; init; }
    public int FilesProcessed { get; init; }
    public int TotalFiles { get; init; }
    public string? CurrentFile { get; init; }
    public double PercentComplete => TotalFiles > 0 
        ? (FilesProcessed * 100.0) / TotalFiles 
        : 0;
}

/// <summary>
/// Represents scan statistics.
/// </summary>
public sealed record ScanStatistics
{
    public int TotalFilesScanned { get; init; }
    public int NewFilesAdded { get; init; }
    public int ExistingFilesUpdated { get; init; }
    public int FilesWithoutId { get; init; }
    public int ErrorCount { get; init; }
    public TimeSpan Duration { get; init; }
}
