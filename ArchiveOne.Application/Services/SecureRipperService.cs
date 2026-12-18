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

    public SecureRipperService(ICdDrive drive, ILogger<SecureRipperService> logger, RippingConfiguration? config = null)
    {
        _drive = drive ?? throw new ArgumentNullException(nameof(drive));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _config = config ?? new RippingConfiguration();
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ReadOnlyMemory<byte>> StreamTrackSecurelyAsync(
        Track track,
        OffsetReadContext readContext,
        IProgress<RippingProgress>? progress = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readContext);

        var validation = ValidateTrack(track);
        if (validation.IsFailure)
        {
            _logger.LogError("{Error}", validation.Error!.Value.Message);
            throw new InvalidOperationException(validation.Error.Value.Message);
        }

        var planResult = TrackReadPlan.Create(track, readContext);
        if (planResult.IsFailure)
        {
            _logger.LogError("{Error}", planResult.Error!.Value.Message);
            throw new SecureRipException(planResult.Error.Value);
        }

        var plan = planResult.Value;
        var statistics = new RipStatistics();

        // The offset shift (ADR 003 section 3.1): drop SkipBytes from the start of the shifted
        // sectors and keep exactly the TOC length; the excess tail of the last sector is dropped.
        int skipBytes = plan.SkipBytes;
        long remainingBytes = plan.OutputBytes;

        await foreach (var chunk in ReadVerifiedChunksAsync(
            track, plan, readContext.ReadOffsetSamples, progress, statistics, cancellationToken))
        {
            if (chunk.IsFailure)
            {
                // Carry the original error (code included) to the pipeline
                throw new SecureRipException(chunk.Error!.Value);
            }

            var data = chunk.Value;
            int start = skipBytes;
            skipBytes = 0;
            int length = (int)Math.Min(data.Length - start, remainingBytes);
            if (length <= 0)
            {
                continue;
            }

            remainingBytes -= length;
            statistics.OutputBytes += length;

            // Yield the chunk immediately
            yield return new ReadOnlyMemory<byte>(data, start, length);
        }

        // Log completion
        _logger.LogInformation("Streaming rip completed for Track {TrackNumber}. " +
                              "Total sectors: {TotalSectors}, Total bytes: {TotalBytes}, " +
                              "Errors: {ErrorCount}, Retries: {RetryCount}, Zero-filled samples: {ZeroFilledSamples}",
            track.Number, statistics.ProcessedSectors, statistics.OutputBytes,
            statistics.ErrorCount, statistics.RetryCount, plan.ZeroFilledSamples);

        // Verify the bytes read from the drive and the bytes yielded
        var expectedReadBytes = (long)(plan.ReadEndSector - plan.ReadStartSector) * CdAudio.BytesPerRawSector;
        if (statistics.BytesRead != expectedReadBytes || statistics.OutputBytes != plan.OutputBytes)
        {
            _logger.LogError("Total bytes mismatch: expected {Expected}, got {Actual}",
                plan.OutputBytes, statistics.OutputBytes);
            throw new SecureRipException(new Error(ErrorCodes.ReadError,
                $"Incomplete audio read for Track {track.Number}: expected {plan.OutputBytes} bytes, got {statistics.OutputBytes}"));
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
    /// Produces the shifted sectors [FirstSector, EndSector) of the plan chunk by chunk.
    /// Sectors inside the readable range are read through the selected strategy (verified and
    /// size-checked as before, including sectors of the neighbouring tracks); sectors outside
    /// it are never read and yield zeros (ADR 003 sections 3.2 and 3.3). A chunk never spans
    /// a bound. Progress is reported after each chunk has been consumed.
    /// Yields the chunks in order; on the first error yields a single failure and stops.
    /// </summary>
    private async IAsyncEnumerable<Result<byte[]>> ReadVerifiedChunksAsync(
        Track track,
        TrackReadPlan plan,
        int readOffsetSamples,
        IProgress<RippingProgress>? progress,
        RipStatistics statistics,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var totalSectors = plan.EndSector - plan.FirstSector;

        var (strategy, supportsC2) = await SelectStrategyAsync(cancellationToken);

        // Log ripping start
        _logger.LogInformation("Starting streaming rip for Track {TrackNumber}", track.Number);
        _logger.LogInformation("Ripping strategy: {Strategy}", strategy.Name);
        _logger.LogInformation("Bulk sector count: {BulkCount}", _config.BulkSectorCount);
        _logger.LogInformation("Track sectors: {StartSector} to {EndSector} ({TotalSectors} sectors)",
            track.StartFrame, track.EndFrame, track.EndFrame - track.StartFrame);
        _logger.LogInformation("Read offset: {Offset} samples; physical sectors {FirstSector} to {EndSector}, " +
                              "read {ReadStart} to {ReadEnd}, skip {SkipBytes} bytes",
            readOffsetSamples, plan.FirstSector, plan.EndSector, plan.ReadStartSector, plan.ReadEndSector, plan.SkipBytes);
        if (plan.ZeroFilledSamples > 0)
        {
            _logger.LogInformation("Track {TrackNumber}: {Leading} leading and {Trailing} trailing samples " +
                                  "lie outside the readable bounds and are zero-filled",
                track.Number, plan.LeadingZeroSamples, plan.TrailingZeroSamples);
        }
        _logger.LogInformation("Expected total bytes: {TotalBytes} bytes", plan.OutputBytes);

        // Report initial progress
        ReportProgress(progress, 0, totalSectors, 0, 0, supportsC2, strategy.Name);

        // Process the shifted range in chunks
        for (int sector = plan.FirstSector; sector < plan.EndSector;)
        {
            cancellationToken.ThrowIfCancellationRequested();

            bool readable = sector >= plan.ReadStartSector && sector < plan.ReadEndSector;
            int segmentEnd = sector < plan.ReadStartSector
                ? Math.Min(plan.ReadStartSector, plan.EndSector)
                : readable ? plan.ReadEndSector : plan.EndSector;
            int remainingSectors = Math.Min(_config.BulkSectorCount, segmentEnd - sector);

            byte[] chunk;
            if (readable)
            {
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

                chunk = result.Value.Data;
                statistics.RetryCount += result.Value.RetryCount;
                statistics.ErrorCount += result.Value.ErrorCount;

                // Verify chunk size: a short chunk would silently drop audio
                var expectedChunkSize = remainingSectors * CdAudio.BytesPerRawSector;
                if (chunk.Length != expectedChunkSize)
                {
                    _logger.LogError("Incomplete audio read at sector {Sector}: expected {Expected} bytes, got {Actual}",
                        sector, expectedChunkSize, chunk.Length);
                    yield return Result<byte[]>.Failure(new Error(ErrorCodes.ReadError,
                        $"Incomplete audio read at sector {sector}: expected {expectedChunkSize} bytes, got {chunk.Length}"));
                    yield break;
                }

                statistics.BytesRead += chunk.Length;
            }
            else
            {
                // Outside the readable bounds: never read, the samples are zero
                _logger.LogDebug("Zero-filling sectors {Start}-{End} outside the readable bounds",
                    sector, sector + remainingSectors - 1);
                chunk = new byte[remainingSectors * CdAudio.BytesPerRawSector];
            }

            yield return Result<byte[]>.Success(chunk);

            statistics.ProcessedSectors += remainingSectors;

            // Report progress
            ReportProgress(progress, statistics.ProcessedSectors, totalSectors,
                statistics.ErrorCount, statistics.RetryCount, supportsC2, strategy.Name);

            _logger.LogTrace("Processed chunk: sectors {Start}-{End} ({Count} sectors, {Bytes} bytes, total read: {TotalBytes} bytes)",
                sector, sector + remainingSectors - 1, remainingSectors, chunk.Length, statistics.BytesRead);

            sector += remainingSectors;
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
        public long OutputBytes { get; set; }
    }
}
