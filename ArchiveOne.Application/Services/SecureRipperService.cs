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
        var validation = ValidateTrack(track);
        if (validation.IsFailure)
        {
            return Result<byte[]>.Failure(validation.Error!.Value);
        }

        var statistics = new RipStatistics();
        var audioData = new List<byte>(validation.Value * BytesPerSector);

        await foreach (var chunk in ReadVerifiedChunksAsync(
            track, validation.Value, "secure ripping", progress, statistics, cancellationToken))
        {
            if (chunk.IsFailure)
            {
                return Result<byte[]>.Failure(chunk.Error!.Value);
            }

            audioData.AddRange(chunk.Value);
        }

        // Log completion
        _logger.LogInformation("Ripping completed for Track {TrackNumber}. " +
                              "Total errors: {ErrorCount}, Total retries: {RetryCount}",
            track.Number, statistics.ErrorCount, statistics.RetryCount);

        return Result<byte[]>.Success(audioData.ToArray());
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ReadOnlyMemory<byte>> StreamTrackSecurelyAsync(
        Track track,
        IProgress<RippingProgress>? progress = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var validation = ValidateTrack(track);
        if (validation.IsFailure)
        {
            _logger.LogError("{Error}", validation.Error!.Value.Message);
            throw new InvalidOperationException(validation.Error.Value.Message);
        }

        var totalSectors = validation.Value;
        var statistics = new RipStatistics();

        await foreach (var chunk in ReadVerifiedChunksAsync(
            track, totalSectors, "streaming rip", progress, statistics, cancellationToken))
        {
            if (chunk.IsFailure)
            {
                // Carry the original error (code included) to the pipeline
                throw new SecureRipException(chunk.Error!.Value);
            }

            // Yield the chunk immediately
            yield return new ReadOnlyMemory<byte>(chunk.Value);
        }

        // Log completion
        _logger.LogInformation("Streaming rip completed for Track {TrackNumber}. " +
                              "Total sectors: {TotalSectors}, Total bytes: {TotalBytes}, " +
                              "Errors: {ErrorCount}, Retries: {RetryCount}",
            track.Number, statistics.ProcessedSectors, statistics.BytesRead,
            statistics.ErrorCount, statistics.RetryCount);

        // Verify total bytes
        var expectedTotalBytes = totalSectors * BytesPerSector;
        if (statistics.BytesRead != expectedTotalBytes)
        {
            _logger.LogError("Total bytes mismatch: expected {Expected}, got {Actual}",
                expectedTotalBytes, statistics.BytesRead);
            throw new SecureRipException(new Error(ErrorCodes.ReadError,
                $"Incomplete audio read for Track {track.Number}: expected {expectedTotalBytes} bytes, got {statistics.BytesRead}"));
        }
    }

    /// <summary>
    /// Checks that the track can be ripped and returns its sector count.
    /// </summary>
    private static Result<int> ValidateTrack(Track track)
    {
        if (!track.IsAudioTrack)
        {
            return Result<int>.Failure(
                new Error(ErrorCodes.InvalidOperation, "Cannot rip non-audio track")
            );
        }

        var totalSectors = track.EndFrame - track.StartFrame;
        if (totalSectors <= 0)
        {
            return Result<int>.Failure(
                new Error(ErrorCodes.InvalidOperation, "Invalid track: end sector must be greater than start sector")
            );
        }

        return Result<int>.Success(totalSectors);
    }

    /// <summary>
    /// Reads a validated track chunk by chunk through the selected strategy, verifying
    /// each chunk's size and reporting progress after each chunk has been consumed.
    /// Yields the chunks in order; on the first error yields a single failure and stops.
    /// </summary>
    private async IAsyncEnumerable<Result<byte[]>> ReadVerifiedChunksAsync(
        Track track,
        int totalSectors,
        string ripKind,
        IProgress<RippingProgress>? progress,
        RipStatistics statistics,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var startSector = track.StartFrame;
        var endSector = track.EndFrame;

        var (strategy, supportsC2) = await SelectStrategyAsync(cancellationToken);

        // Log ripping start
        _logger.LogInformation("Starting {RipKind} for Track {TrackNumber}", ripKind, track.Number);
        _logger.LogInformation("Ripping strategy: {Strategy}", strategy.Name);
        _logger.LogInformation("Bulk sector count: {BulkCount}", _config.BulkSectorCount);
        _logger.LogInformation("Track sectors: {StartSector} to {EndSector} ({TotalSectors} sectors)",
            startSector, endSector, totalSectors);
        _logger.LogInformation("Expected total bytes: {TotalBytes} bytes", totalSectors * BytesPerSector);

        // Report initial progress
        ReportProgress(progress, 0, totalSectors, 0, 0, supportsC2, strategy.Name);

        // Process track in chunks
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
                yield return Result<byte[]>.Failure(result.Error.Value);
                yield break;
            }

            var chunk = result.Value.Data;
            statistics.RetryCount += result.Value.RetryCount;
            statistics.ErrorCount += result.Value.ErrorCount;

            // Verify chunk size: a short chunk would silently drop audio
            var expectedChunkSize = remainingSectors * BytesPerSector;
            if (chunk.Length != expectedChunkSize)
            {
                _logger.LogError("Incomplete audio read at sector {Sector}: expected {Expected} bytes, got {Actual}",
                    sector, expectedChunkSize, chunk.Length);
                yield return Result<byte[]>.Failure(new Error(ErrorCodes.ReadError,
                    $"Incomplete audio read at sector {sector}: expected {expectedChunkSize} bytes, got {chunk.Length}"));
                yield break;
            }

            statistics.BytesRead += chunk.Length;

            yield return Result<byte[]>.Success(chunk);

            statistics.ProcessedSectors += remainingSectors;

            // Report progress
            ReportProgress(progress, statistics.ProcessedSectors, totalSectors,
                statistics.ErrorCount, statistics.RetryCount, supportsC2, strategy.Name);

            _logger.LogTrace("Read chunk: sectors {Start}-{End} ({Count} sectors, {Bytes} bytes, total: {TotalBytes} bytes)",
                sector, sector + remainingSectors - 1, remainingSectors, chunk.Length, statistics.BytesRead);
        }
    }

    private async Task<(IRippingStrategy Strategy, bool SupportsC2)> SelectStrategyAsync(CancellationToken cancellationToken)
    {
         bool supportsC2 = await _drive.SupportsC2Async(cancellationToken);

         if (supportsC2)
         {
             // C2 error pointer ripping is not implemented, so Multiple-Read Verification is always used.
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

    /// <summary>
    /// Running totals of one track rip.
    /// </summary>
    private sealed class RipStatistics
    {
        public int ErrorCount { get; set; }
        public int RetryCount { get; set; }
        public int ProcessedSectors { get; set; }
        public long BytesRead { get; set; }
    }
}
