using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services.RippingStrategies;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Services;

/// <summary>
/// Implementation of secure CD ripping service using Strategy Pattern.
/// </summary>
public sealed class SecureRipperService : ISecureRipperService
{
    private readonly ICdDrive _drive;
    private readonly ILogger<SecureRipperService> _logger;
    private readonly RippingConfiguration _config;

    private const int BytesPerSector = 2352; // CD-DA raw sector size

    public SecureRipperService(ICdDrive drive, ILogger<SecureRipperService> logger, RippingConfiguration? config = null)
    {
        _drive = drive ?? throw new ArgumentNullException(nameof(drive));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _config = config ?? new RippingConfiguration();
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> ReadTrackSecurelyAsync(
        Track track,
        IProgress<RippingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!track.IsAudioTrack)
        {
            return Result<byte[]>.Failure(
                new Error(ErrorCodes.InvalidOperation, "Cannot rip non-audio track")
            );
        }

        var startSector = track.StartFrame;
        var endSector = track.EndFrame;
        var totalSectors = endSector - startSector;

        if (totalSectors <= 0)
        {
            return Result<byte[]>.Failure(
                new Error(ErrorCodes.InvalidOperation, "Invalid track: end sector must be greater than start sector")
            );
        }

        var (strategy, supportsC2) = await SelectStrategyAsync(cancellationToken);

        // Log ripping start
        _logger.LogInformation("Starting secure ripping for Track {TrackNumber}", track.Number);
        _logger.LogInformation("Ripping strategy: {Strategy}", strategy.Name);
        _logger.LogInformation("Bulk sector count: {BulkCount}", _config.BulkSectorCount);
        _logger.LogInformation("Track sectors: {StartSector} to {EndSector} ({TotalSectors} sectors)",
            startSector, endSector, totalSectors);

        // Report initial progress
        ReportProgress(progress, 0, totalSectors, 0, 0, supportsC2, strategy.Name);

        var audioData = new List<byte>(totalSectors * BytesPerSector);
        int errorCount = 0;
        int retryCount = 0;

        // Process track in chunks
        for (int sector = startSector; sector < endSector; sector += _config.BulkSectorCount)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int remainingSectors = Math.Min(_config.BulkSectorCount, endSector - sector);

            // Delegate to strategy
            var result = await strategy.ReadChunkAsync(sector, remainingSectors, cancellationToken);

            if (result.IsFailure)
            {
                _logger.LogError("Failed to read sectors {StartSector}-{EndSector}: {Error}",
                    sector, sector + remainingSectors - 1, result.Error!.Value.Message);
                return Result<byte[]>.Failure(result.Error.Value);
            }

            var chunk = result.Value.Data;
            retryCount += result.Value.RetryCount;
            errorCount += result.Value.ErrorCount;

            // Verify chunk size: a short chunk would silently drop audio
            var expectedChunkSize = remainingSectors * BytesPerSector;
            if (chunk.Length != expectedChunkSize)
            {
                _logger.LogError("Incomplete audio read at sector {Sector}: expected {Expected} bytes, got {Actual}",
                    sector, expectedChunkSize, chunk.Length);
                return Result<byte[]>.Failure(new Error(ErrorCodes.ReadError,
                    $"Incomplete audio read at sector {sector}: expected {expectedChunkSize} bytes, got {chunk.Length}"));
            }

            audioData.AddRange(chunk);

            // Report progress
            int currentSector = sector - startSector + remainingSectors;
            ReportProgress(progress, currentSector, totalSectors, errorCount, retryCount, supportsC2, strategy.Name);
        }

        // Log completion
        _logger.LogInformation("Ripping completed for Track {TrackNumber}. " +
                              "Total errors: {ErrorCount}, Total retries: {RetryCount}",
            track.Number, errorCount, retryCount);

        return Result<byte[]>.Success(audioData.ToArray());
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ReadOnlyMemory<byte>> StreamTrackSecurelyAsync(
        Track track,
        IProgress<RippingProgress>? progress = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!track.IsAudioTrack)
        {
            _logger.LogError("Cannot rip non-audio track");
            throw new InvalidOperationException("Cannot rip non-audio track");
        }

        var startSector = track.StartFrame;
        var endSector = track.EndFrame;
        var totalSectors = endSector - startSector;

        if (totalSectors <= 0)
        {
            _logger.LogError("Invalid track: end sector must be greater than start sector");
            throw new InvalidOperationException("Invalid track: end sector must be greater than start sector");
        }

        var (strategy, supportsC2) = await SelectStrategyAsync(cancellationToken);

        // Log ripping start
        _logger.LogInformation("Starting streaming rip for Track {TrackNumber}", track.Number);
        _logger.LogInformation("Ripping strategy: {Strategy}", strategy.Name);
        _logger.LogInformation("Bulk sector count: {BulkCount}", _config.BulkSectorCount);
        _logger.LogInformation("Track sectors: {StartSector} to {EndSector} ({TotalSectors} sectors)",
            startSector, endSector, totalSectors);
        _logger.LogInformation("Expected total bytes: {TotalBytes} bytes", totalSectors * BytesPerSector);

        // Report initial progress
        ReportProgress(progress, 0, totalSectors, 0, 0, supportsC2, strategy.Name);

        int errorCount = 0;
        int retryCount = 0;
        int processedSectors = 0;
        long totalBytesRead = 0;

        // Stream track in chunks
        for (int sector = startSector; sector < endSector; sector += _config.BulkSectorCount)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int remainingSectors = Math.Min(_config.BulkSectorCount, endSector - sector);

            _logger.LogDebug("Reading sectors {Start}-{End} ({Count} sectors)",
                sector, sector + remainingSectors - 1, remainingSectors);

            // Delegate to strategy
            var result = await strategy.ReadChunkAsync(sector, remainingSectors, cancellationToken);

            if (result.IsFailure)
            {
                _logger.LogError("Failed to read sectors {StartSector}-{EndSector}: {Error}",
                    sector, sector + remainingSectors - 1, result.Error!.Value.Message);
                // Carry the original error (code included) to the pipeline
                throw new SecureRipException(result.Error.Value);
            }

            var chunk = result.Value.Data;
            retryCount += result.Value.RetryCount;
            errorCount += result.Value.ErrorCount;

            // Verify chunk size
            var expectedChunkSize = remainingSectors * BytesPerSector;
            if (chunk.Length != expectedChunkSize)
            {
                throw new SecureRipException(new Error(ErrorCodes.ReadError,
                    $"Incomplete audio read at sector {sector}: expected {expectedChunkSize} bytes, got {chunk.Length}"));
            }

            totalBytesRead += chunk.Length;

            // Yield the chunk immediately
            yield return new ReadOnlyMemory<byte>(chunk);

            processedSectors += remainingSectors;

            // Report progress
            ReportProgress(progress, processedSectors, totalSectors, errorCount, retryCount, supportsC2, strategy.Name);

            _logger.LogTrace("Streamed chunk: sectors {Start}-{End} ({Count} sectors, {Bytes} bytes, total: {TotalBytes} bytes)",
                sector, sector + remainingSectors - 1, remainingSectors, chunk.Length, totalBytesRead);
        }

        // Log completion
        _logger.LogInformation("Streaming rip completed for Track {TrackNumber}. " +
                              "Total sectors: {TotalSectors}, Total bytes: {TotalBytes}, " +
                              "Errors: {ErrorCount}, Retries: {RetryCount}",
            track.Number, processedSectors, totalBytesRead, errorCount, retryCount);

        // Verify total bytes
        var expectedTotalBytes = totalSectors * BytesPerSector;
        if (totalBytesRead != expectedTotalBytes)
        {
            _logger.LogError("Total bytes mismatch: expected {Expected}, got {Actual}",
                expectedTotalBytes, totalBytesRead);
            throw new SecureRipException(new Error(ErrorCodes.ReadError,
                $"Incomplete audio read for Track {track.Number}: expected {expectedTotalBytes} bytes, got {totalBytesRead}"));
        }
    }

    private async Task<(IRippingStrategy Strategy, bool SupportsC2)> SelectStrategyAsync(CancellationToken cancellationToken)
    {
         bool supportsC2 = await _drive.SupportsC2Async(cancellationToken);

         if (supportsC2)
         {
             // C2RippingStrategy is not implemented yet (it always fails), so never select it.
             _logger.LogInformation("Drive reports C2 support, but C2 strategy is not implemented; using Multiple-Read Verification");
         }

         return (new MultiReadRippingStrategy(_drive, _logger, _config), supportsC2);
    }

    /// <summary>
    /// Reports ripping progress to the progress reporter.
    /// </summary>
    private void ReportProgress(
        IProgress<RippingProgress>? progress,
        int currentSector,
        int totalSectors,
        int errorCount,
        int retryCount,
        bool c2Supported,
        string strategy)
    {
        progress?.Report(new RippingProgress
        {
            CurrentSector = currentSector,
            TotalSectors = totalSectors,
            ErrorCount = errorCount,
            RetryCount = retryCount,
            C2Supported = c2Supported,
            RippingStrategy = strategy
        });
    }
}
