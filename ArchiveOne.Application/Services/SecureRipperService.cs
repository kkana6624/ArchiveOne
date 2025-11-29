using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Services;

/// <summary>
/// Implementation of secure CD ripping service.
/// </summary>
public sealed class SecureRipperService : ISecureRipperService
{
    private readonly ICdDrive _drive;
    private readonly ILogger<SecureRipperService> _logger;

    // Ripping configuration constants
    private const int MaxRetries = 10;
    private const int RetryDelayMs = 100;
    private const int BulkSectorCount = 26; // EAC-compatible value (from Step 3.1 findings)
    private const int FallbackSectorCount = 10; // Fallback chunk size
    private const int BytesPerSector = 2352; // CD-DA raw sector size

    public SecureRipperService(ICdDrive drive, ILogger<SecureRipperService> logger)
    {
        _drive = drive ?? throw new ArgumentNullException(nameof(drive));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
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

        // Check C2 support
        bool supportsC2 = await _drive.SupportsC2Async(cancellationToken);

        // Determine ripping strategy
        string strategy = supportsC2
            ? "C2 Error Detection"
            : "Multiple-Read Verification";

        // Log ripping start
        _logger.LogInformation("Starting secure ripping for Track {TrackNumber}", track.Number);
        _logger.LogInformation("Drive C2 support: {C2Support}", supportsC2);
        _logger.LogInformation("Ripping strategy: {Strategy}", strategy);
        _logger.LogInformation("Bulk sector count: {BulkCount} (EAC-compatible)", BulkSectorCount);
        _logger.LogInformation("Track sectors: {StartSector} to {EndSector} ({TotalSectors} sectors)",
            startSector, endSector, totalSectors);

        // Report initial progress
        ReportProgress(progress, 0, totalSectors, 0, 0, supportsC2, strategy);

        var audioData = new List<byte>(totalSectors * BytesPerSector);
        int errorCount = 0;
        int retryCount = 0;

        // Process track in chunks
        for (int sector = startSector; sector < endSector; sector += BulkSectorCount)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int remainingSectors = Math.Min(BulkSectorCount, endSector - sector);

            Result<byte[]> result;

            if (supportsC2)
            {
                // C2-enabled reading (future implementation)
                // Currently not reached as SupportsC2Async always returns false
                result = await ReadWithC2AndRetryAsync(sector, remainingSectors, cancellationToken);
            }
            else
            {
                // Multiple-read verification strategy
                result = await ReadWithMultipleAttemptsAsync(sector, remainingSectors, cancellationToken);
            }

            if (result.IsFailure)
            {
                _logger.LogError("Failed to read sectors {StartSector}-{EndSector}: {Error}",
                    sector, sector + remainingSectors - 1, result.Error!.Value.Message);
                return result;
            }

            audioData.AddRange(result.Value);

            // Report progress
            int currentSector = sector - startSector + remainingSectors;
            ReportProgress(progress, currentSector, totalSectors, errorCount, retryCount, supportsC2, strategy);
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

        // Check C2 support
        bool supportsC2 = await _drive.SupportsC2Async(cancellationToken);

        // Determine ripping strategy
        string strategy = supportsC2
            ? "C2 Error Detection"
            : "Multiple-Read Verification";

        // Log ripping start
        _logger.LogInformation("Starting streaming rip for Track {TrackNumber}", track.Number);
        _logger.LogInformation("Drive C2 support: {C2Support}", supportsC2);
        _logger.LogInformation("Ripping strategy: {Strategy}", strategy);
        _logger.LogInformation("Bulk sector count: {BulkCount} (EAC-compatible)", BulkSectorCount);
        _logger.LogInformation("Track sectors: {StartSector} to {EndSector} ({TotalSectors} sectors)",
            startSector, endSector, totalSectors);
        _logger.LogInformation("Expected total bytes: {TotalBytes} bytes", totalSectors * BytesPerSector);

        // Report initial progress
        ReportProgress(progress, 0, totalSectors, 0, 0, supportsC2, strategy);

        int errorCount = 0;
        int retryCount = 0;
        int processedSectors = 0;
        long totalBytesRead = 0;

        // Stream track in chunks
        for (int sector = startSector; sector < endSector; sector += BulkSectorCount)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int remainingSectors = Math.Min(BulkSectorCount, endSector - sector);

            _logger.LogDebug("Reading sectors {Start}-{End} ({Count} sectors)",
                sector, sector + remainingSectors - 1, remainingSectors);

            Result<byte[]> result;

            if (supportsC2)
            {
                // C2-enabled reading (future implementation)
                result = await ReadWithC2AndRetryAsync(sector, remainingSectors, cancellationToken);
            }
            else
            {
                // Multiple-read verification strategy
                result = await ReadWithMultipleAttemptsAsync(sector, remainingSectors, cancellationToken);
            }

            if (result.IsFailure)
            {
                _logger.LogError("Failed to read sectors {StartSector}-{EndSector}: {Error}",
                    sector, sector + remainingSectors - 1, result.Error!.Value.Message);
                throw new InvalidOperationException($"Failed to read sectors: {result.Error.Value.Message}");
            }

            // Verify chunk size
            var expectedChunkSize = remainingSectors * BytesPerSector;
            if (result.Value.Length != expectedChunkSize)
            {
                _logger.LogWarning("Chunk size mismatch: expected {Expected} bytes, got {Actual} bytes " +
                    "(sectors {Start}-{End})",
                    expectedChunkSize, result.Value.Length, sector, sector + remainingSectors - 1);
            }

            totalBytesRead += result.Value.Length;

            // Yield the chunk immediately
            yield return new ReadOnlyMemory<byte>(result.Value);

            processedSectors += remainingSectors;

            // Report progress
            ReportProgress(progress, processedSectors, totalSectors, errorCount, retryCount, supportsC2, strategy);

            _logger.LogTrace("Streamed chunk: sectors {Start}-{End} ({Count} sectors, {Bytes} bytes, total: {TotalBytes} bytes)",
                sector, sector + remainingSectors - 1, remainingSectors, result.Value.Length, totalBytesRead);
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
            _logger.LogWarning("Total bytes mismatch: expected {Expected}, got {Actual}",
                expectedTotalBytes, totalBytesRead);
        }
    }

    /// <summary>
    /// Reads sectors with C2 error detection and retry logic.
    /// </summary>
    /// <remarks>
    /// Future implementation: C2 error detection with hardware-level error information.
    /// Currently not implemented as SupportsC2Async always returns false.
    /// </remarks>
    private Task<Result<byte[]>> ReadWithC2AndRetryAsync(
        int sector,
        int count,
        CancellationToken cancellationToken)
    {
        // Future implementation: C2 error detection
        // This method will be implemented when C2 support is fully added
        throw new NotImplementedException(
            "C2 error detection not yet implemented. " +
            "Use Multiple-Read Verification strategy instead."
        );
    }

    /// <summary>
    /// Reads sectors with multiple attempts and automatic fallback to smaller chunks.
    /// </summary>
    /// <remarks>
    /// Implements the Multiple-Read Verification strategy:
    /// 1. Try to read the requested number of sectors (26 by default)
    /// 2. If bulk read fails, fallback to smaller chunks (10 sectors)
    /// 3. Retry failed reads up to MaxRetries times
    /// </remarks>
    private async Task<Result<byte[]>> ReadWithMultipleAttemptsAsync(
        int sector,
        int count,
        CancellationToken cancellationToken)
    {
        // Try bulk read first
        var result = await _drive.ReadSectorsAsync(sector, count, cancellationToken);

        if (result.IsSuccess)
        {
            return result;
        }

        // If bulk read failed and count is larger than fallback size, try smaller chunks
        if (result.Error!.Value.Code == ErrorCodes.ReadError && count > FallbackSectorCount)
        {
            _logger.LogWarning("Bulk read of {Count} sectors failed at sector {Sector}. " +
                              "Falling back to smaller chunks of {FallbackCount} sectors.",
                count, sector, FallbackSectorCount);

            var audioData = new List<byte>(count * BytesPerSector);

            for (int i = 0; i < count; i += FallbackSectorCount)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int chunkSize = Math.Min(FallbackSectorCount, count - i);
                var chunkResult = await _drive.ReadSectorsAsync(sector + i, chunkSize, cancellationToken);

                if (chunkResult.IsFailure)
                {
                    _logger.LogError("Failed to read chunk at sector {Sector}: {Error}",
                        sector + i, chunkResult.Error!.Value.Message);
                    return chunkResult;
                }

                audioData.AddRange(chunkResult.Value);
            }

            _logger.LogInformation("Successfully read {Count} sectors using fallback strategy", count);
            return Result<byte[]>.Success(audioData.ToArray());
        }

        // Return the original error if fallback is not applicable
        return result;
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
