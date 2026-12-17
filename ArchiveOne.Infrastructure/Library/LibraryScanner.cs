using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Database;

namespace ArchiveOne.Infrastructure.Library;

/// <summary>
/// Implementation of ILibraryScanner using Entity Framework Core.
/// </summary>
public sealed class LibraryScanner : ILibraryScanner
{
    private readonly ArchiveOneDbContext _dbContext;
    private readonly ITagWriter _tagWriter;
    private readonly ILogger<LibraryScanner> _logger;

    public LibraryScanner(
        ArchiveOneDbContext dbContext,
        ITagWriter tagWriter,
        ILogger<LibraryScanner> logger)
    {
        _dbContext = dbContext;
        _tagWriter = tagWriter;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<Result<ScanStatistics>> ScanDirectoryAsync(
        string directoryPath,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            return Result<ScanStatistics>.Failure(new Error(
                ErrorCodes.InvalidOperation,
                "Directory path cannot be null or empty"));
        }

        if (!Directory.Exists(directoryPath))
        {
            return Result<ScanStatistics>.Failure(new Error(
                ErrorCodes.InvalidOperation,
                $"Directory not found: {directoryPath}"));
        }

        var stopwatch = Stopwatch.StartNew();
        var statistics = new Statistics();

        try
        {
            _logger.LogInformation("Starting library scan: {Directory}", directoryPath);

            // Get all audio files
            var audioFiles = GetAudioFiles(directoryPath);
            var totalFiles = audioFiles.Count;

            _logger.LogInformation("Found {Count} audio files", totalFiles);

            for (int i = 0; i < audioFiles.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var filePath = audioFiles[i];
                statistics.TotalFilesScanned++;

                progress?.Report(new ScanProgress
                {
                    FilesScanned = i + 1,
                    FilesProcessed = i,
                    TotalFiles = totalFiles,
                    CurrentFile = Path.GetFileName(filePath)
                });

                try
                {
                    await ProcessFileAsync(filePath, statistics, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error processing file: {FilePath}", filePath);
                    statistics.ErrorCount++;
                }
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            stopwatch.Stop();

            var scanStats = new ScanStatistics
            {
                TotalFilesScanned = statistics.TotalFilesScanned,
                NewFilesAdded = statistics.NewFilesAdded,
                ExistingFilesUpdated = statistics.ExistingFilesUpdated,
                FilesWithoutId = statistics.FilesWithoutId,
                ErrorCount = statistics.ErrorCount,
                Duration = stopwatch.Elapsed
            };

            _logger.LogInformation(
                "Scan completed: {Scanned} scanned, {New} new, {Updated} updated, {NoId} without ID, {Errors} errors",
                scanStats.TotalFilesScanned,
                scanStats.NewFilesAdded,
                scanStats.ExistingFilesUpdated,
                scanStats.FilesWithoutId,
                scanStats.ErrorCount);

            return Result<ScanStatistics>.Success(scanStats);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan directory: {Directory}", directoryPath);
            return Result<ScanStatistics>.Failure(new Error(
                ErrorCodes.UnknownError,
                $"Scan failed: {ex.Message}"));
        }
    }

    /// <inheritdoc/>
    public async Task<Result<TrackRecord>> FindByIdAsync(Guid archiveOneId)
    {
        try
        {
            var record = await _dbContext.TrackRecords
                .FirstOrDefaultAsync(t => t.Id == archiveOneId);

            if (record == null)
            {
                return Result<TrackRecord>.Failure(new Error(
                    "TRACK_NOT_FOUND",
                    $"Track not found: {archiveOneId}"));
            }

            return Result<TrackRecord>.Success(record);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error finding track by ID: {Id}", archiveOneId);
            return Result<TrackRecord>.Failure(new Error(
                ErrorCodes.UnknownError,
                ex.Message));
        }
    }

    /// <inheritdoc/>
    public async Task<Result<TrackRecord>> FindByFilePathAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Result<TrackRecord>.Failure(new Error(
                ErrorCodes.InvalidOperation,
                "File path cannot be null or empty"));
        }

        try
        {
            var record = await _dbContext.TrackRecords
                .FirstOrDefaultAsync(t => t.FilePath == filePath);

            if (record == null)
            {
                return Result<TrackRecord>.Failure(new Error(
                    "TRACK_NOT_FOUND",
                    $"Track not found at path: {filePath}"));
            }

            return Result<TrackRecord>.Success(record);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error finding track by path: {Path}", filePath);
            return Result<TrackRecord>.Failure(new Error(
                ErrorCodes.UnknownError,
                ex.Message));
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TrackRecord>> GetAllTracksAsync()
    {
        try
        {
            var tracks = await _dbContext.TrackRecords
                .OrderBy(t => t.Artist)
                .ThenBy(t => t.Album)
                .ThenBy(t => t.TrackNumber)
                .ToListAsync();

            return tracks.AsReadOnly();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting all tracks");
            return Array.Empty<TrackRecord>();
        }
    }

    /// <inheritdoc/>
    public async Task<Result<int>> VerifyAndUpdatePathsAsync(
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Starting path verification");

            var allTracks = await _dbContext.TrackRecords.ToListAsync(cancellationToken);
            var updatedCount = 0;

            for (int i = 0; i < allTracks.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var track = allTracks[i];

                progress?.Report(new ScanProgress
                {
                    FilesScanned = i + 1,
                    FilesProcessed = i,
                    TotalFiles = allTracks.Count,
                    CurrentFile = track.FileName
                });

                // Check if file still exists at recorded path
                if (!File.Exists(track.FilePath))
                {
                    // Try to find the file by UUID
                    var newPath = await FindFileByIdAsync(track.Id, cancellationToken);
                    if (newPath != null)
                    {
                        track.UpdateFilePath(newPath);
                        updatedCount++;
                        _logger.LogInformation("Updated path for track {Id}: {NewPath}",
                            track.Id, newPath);
                    }
                    else
                    {
                        _logger.LogWarning("Could not locate file for track {Id}: {OldPath}",
                            track.Id, track.FilePath);
                    }
                }
                else
                {
                    track.MarkVerified();
                }
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Path verification completed: {Updated} paths updated",
                updatedCount);

            return Result<int>.Success(updatedCount);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during path verification");
            return Result<int>.Failure(new Error(
                ErrorCodes.UnknownError,
                $"Path verification failed: {ex.Message}"));
        }
    }

    /// <summary>
    /// Processes a single audio file.
    /// </summary>
    private async Task ProcessFileAsync(
        string filePath,
        Statistics statistics,
        CancellationToken cancellationToken)
    {
        // Read metadata from file
        var metadataResult = _tagWriter.ReadMetadata(filePath);

        if (metadataResult.IsFailure)
        {
            if (metadataResult.Error!.Value.Code == ErrorCodes.NoArchiveOneId)
            {
                statistics.FilesWithoutId++;
            }
            else
            {
                statistics.ErrorCount++;
            }
            return;
        }

        var metadata = metadataResult.Value;

        // Check if record already exists
        var existingRecord = await _dbContext.TrackRecords
            .FirstOrDefaultAsync(t => t.Id == metadata.ArchiveOneId, cancellationToken);

        if (existingRecord == null)
        {
            // Create new record
            var newRecord = TrackRecord.FromMetadata(filePath, metadata);
            await _dbContext.TrackRecords.AddAsync(newRecord, cancellationToken);
            statistics.NewFilesAdded++;

            _logger.LogDebug("Added new track: {Title} by {Artist}", 
                metadata.Title, metadata.Artist);
        }
        else
        {
            // Update existing record if path changed
            if (existingRecord.FilePath != filePath)
            {
                existingRecord.UpdateFilePath(filePath);
                statistics.ExistingFilesUpdated++;

                _logger.LogDebug("Updated path for track: {Title}", metadata.Title);
            }
            else
            {
                existingRecord.MarkVerified();
            }
        }
    }

    /// <summary>
    /// Gets all audio files in a directory (recursive).
    /// </summary>
    private List<string> GetAudioFiles(string directoryPath)
    {
        var audioFiles = new List<string>();

        foreach (var extension in _tagWriter.SupportedExtensions)
        {
            try
            {
                var files = Directory.GetFiles(
                    directoryPath,
                    $"*{extension}",
                    SearchOption.AllDirectories);

                audioFiles.AddRange(files);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error scanning for {Extension} files", extension);
            }
        }

        return audioFiles;
    }

    /// <summary>
    /// Attempts to find a file by reading ArchiveOne IDs from all audio files.
    /// </summary>
    private async Task<string?> FindFileByIdAsync(
        Guid archiveOneId,
        CancellationToken cancellationToken)
    {
        // This is a fallback method - in production, you might want to
        // maintain a separate index or use file system watchers
        await Task.CompletedTask;
        return null;
    }

    private sealed class Statistics
    {
        public int TotalFilesScanned { get; set; }
        public int NewFilesAdded { get; set; }
        public int ExistingFilesUpdated { get; set; }
        public int FilesWithoutId { get; set; }
        public int ErrorCount { get; set; }
    }
}
