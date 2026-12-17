using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Application.Services.RippingStrategies;

/// <summary>
/// Ripping strategy that uses multiple reads to verify data integrity.
/// A chunk is accepted only when <see cref="RippingConfiguration.RequiredMatches"/> reads
/// return identical content. Up to <see cref="RippingConfiguration.MaxRetries"/> additional
/// reads are made when the initial reads do not agree.
/// </summary>
public class MultiReadRippingStrategy : IRippingStrategy
{
    private readonly ICdDrive _drive;
    private readonly ILogger _logger;
    private readonly RippingConfiguration _config;
    private const int BytesPerSector = 2352;

    public MultiReadRippingStrategy(ICdDrive drive, ILogger logger, RippingConfiguration? config = null)
    {
        _drive = drive ?? throw new ArgumentNullException(nameof(drive));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _config = config ?? new RippingConfiguration();
        ValidateConfiguration(_config);
    }

    public string Name => "Multiple-Read Verification";

    public async Task<Result<ChunkReadResult>> ReadChunkAsync(int sector, int count, CancellationToken cancellationToken)
    {
        bool canFallback = count > _config.FallbackSectorCount;

        // Verify at bulk size first. For a large chunk, a read error switches to smaller chunks.
        var result = await ReadVerifiedAsync(sector, count, stopOnReadError: canFallback, cancellationToken);

        if (result.IsSuccess || !canFallback || result.Error!.Value.Code != ErrorCodes.ReadError)
        {
            return result;
        }

        _logger.LogWarning("Bulk read of {Count} sectors failed at sector {Sector}. " +
                          "Falling back to smaller chunks of {FallbackCount} sectors.",
            count, sector, _config.FallbackSectorCount);

        var audioData = new byte[count * BytesPerSector];
        int retryCount = 0;
        int errorCount = 1; // the failed bulk read

        for (int i = 0; i < count; i += _config.FallbackSectorCount)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int chunkSize = Math.Min(_config.FallbackSectorCount, count - i);
            var chunkResult = await ReadVerifiedAsync(sector + i, chunkSize, stopOnReadError: false, cancellationToken);

            if (chunkResult.IsFailure)
            {
                _logger.LogError("Failed to read chunk at sector {Sector}: {Error}",
                    sector + i, chunkResult.Error!.Value.Message);
                return chunkResult;
            }

            Buffer.BlockCopy(chunkResult.Value.Data, 0, audioData, i * BytesPerSector, chunkResult.Value.Data.Length);
            retryCount += chunkResult.Value.RetryCount;
            errorCount += chunkResult.Value.ErrorCount;
        }

        _logger.LogInformation("Successfully read {Count} sectors using fallback strategy", count);
        return new ChunkReadResult(audioData, retryCount, errorCount);
    }

    /// <summary>
    /// Reads the sectors until <see cref="RippingConfiguration.RequiredMatches"/> identical copies
    /// are obtained, making at most RequiredMatches + MaxRetries reads.
    /// </summary>
    /// <param name="stopOnReadError">Return the first read error immediately (used before falling back to smaller chunks).</param>
    private async Task<Result<ChunkReadResult>> ReadVerifiedAsync(
        int sector,
        int count,
        bool stopOnReadError,
        CancellationToken cancellationToken)
    {
        int expectedLength = count * BytesPerSector;
        int maxReads = _config.RequiredMatches + _config.MaxRetries;

        // Distinct contents seen so far and how many reads returned each of them
        var candidates = new List<(byte[] Data, int Matches)>();
        int failedReads = 0;
        int successfulReads = 0;
        Error? lastError = null;

        for (int attempt = 0; attempt < maxReads; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (attempt >= _config.RequiredMatches && _config.RetryDelayMs > 0)
            {
                await Task.Delay(_config.RetryDelayMs, cancellationToken);
            }

            if (attempt > 0)
            {
                await DefeatCacheAsync(sector, count, cancellationToken);
            }

            var read = await _drive.ReadSectorsAsync(sector, count, cancellationToken);

            if (read.IsSuccess && read.Value.Length != expectedLength)
            {
                read = new Error(ErrorCodes.ReadError,
                    $"Incomplete audio read at sector {sector}: expected {expectedLength} bytes, got {read.Value.Length}");
            }

            if (read.IsFailure)
            {
                failedReads++;
                lastError = read.Error ?? new Error(ErrorCodes.ReadError, $"Read failed at sector {sector} ({count} sectors)");
                _logger.LogDebug("Read attempt {Attempt} failed at sector {Sector} ({Count} sectors): {Error}",
                    attempt + 1, sector, count, lastError.Value.Message);

                if (stopOnReadError && lastError.Value.Code == ErrorCodes.ReadError)
                {
                    return lastError.Value;
                }
                continue;
            }

            successfulReads++;
            int index = candidates.FindIndex(c => c.Data.AsSpan().SequenceEqual(read.Value));
            if (index < 0)
            {
                candidates.Add((read.Value, 1));
                index = candidates.Count - 1;
            }
            else
            {
                candidates[index] = (candidates[index].Data, candidates[index].Matches + 1);
            }

            if (candidates[index].Matches >= _config.RequiredMatches)
            {
                int reads = attempt + 1;
                int retryCount = Math.Max(0, reads - _config.RequiredMatches);
                int errorCount = failedReads + (successfulReads - candidates[index].Matches);

                if (retryCount > 0 || errorCount > 0)
                {
                    _logger.LogInformation(
                        "Sectors {Sector}-{End} verified after {Reads} reads (retries: {Retries}, errors: {Errors})",
                        sector, sector + count - 1, reads, retryCount, errorCount);
                }

                return new ChunkReadResult(candidates[index].Data, retryCount, errorCount);
            }
        }

        if (candidates.Count > 1)
        {
            _logger.LogError("Could not verify sectors {Sector}-{End}: no {Required} identical reads in {Reads} attempts",
                sector, sector + count - 1, _config.RequiredMatches, maxReads);
            return new Error(ErrorCodes.UnverifiableSector,
                $"Could not verify sectors {sector}-{sector + count - 1} ({count} sectors): " +
                $"no {_config.RequiredMatches} identical reads in {maxReads} attempts " +
                $"({candidates.Count} different results, {failedReads} failed reads)");
        }

        return lastError ?? new Error(ErrorCodes.ReadError,
            $"Could not read sectors {sector}-{sector + count - 1} ({count} sectors) in {maxReads} attempts");
    }

    /// <summary>
    /// Reads a dummy sector far away from the chunk being verified so that the next read of the
    /// chunk is served by the disc instead of the drive's read cache.
    /// </summary>
    /// <remarks>
    /// The strategy does not know where the disc ends (lead-out), so the dummy sector is chosen by
    /// relative distance: before the chunk when there is room, otherwise after it. A dummy read past
    /// the end of the disc simply fails and is ignored.
    /// Future work: issue READ(12) with the FUA (Force Unit Access) bit via SCSI pass-through, which
    /// tells the drive to bypass its cache. The effect of this approach depends on the drive's cache
    /// size and behavior, and must be verified on real drives.
    /// </remarks>
    private async Task DefeatCacheAsync(int sector, int count, CancellationToken cancellationToken)
    {
        if (!_config.CacheDefeatEnabled)
        {
            return;
        }

        int distance = _config.CacheDefeatDistanceSectors;
        int target = sector >= distance ? sector - distance : sector + count + distance;

        var result = await _drive.ReadSectorsAsync(target, _config.CacheDefeatSectorCount, cancellationToken);
        if (result.IsFailure)
        {
            _logger.LogDebug("Cache-defeat read at sector {Sector} failed (ignored): {Error}",
                target, result.Error?.Message);
        }
    }

    private static void ValidateConfiguration(RippingConfiguration config)
    {
        if (config.RequiredMatches < 2)
            throw new ArgumentOutOfRangeException(nameof(config), config.RequiredMatches,
                $"{nameof(RippingConfiguration.RequiredMatches)} must be at least 2.");
        if (config.MaxRetries < 0)
            throw new ArgumentOutOfRangeException(nameof(config), config.MaxRetries,
                $"{nameof(RippingConfiguration.MaxRetries)} must not be negative.");
        if (config.RetryDelayMs < 0)
            throw new ArgumentOutOfRangeException(nameof(config), config.RetryDelayMs,
                $"{nameof(RippingConfiguration.RetryDelayMs)} must not be negative.");
        if (config.BulkSectorCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(config), config.BulkSectorCount,
                $"{nameof(RippingConfiguration.BulkSectorCount)} must be positive.");
        if (config.FallbackSectorCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(config), config.FallbackSectorCount,
                $"{nameof(RippingConfiguration.FallbackSectorCount)} must be positive.");
        if (config.CacheDefeatSectorCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(config), config.CacheDefeatSectorCount,
                $"{nameof(RippingConfiguration.CacheDefeatSectorCount)} must be positive.");
        if (config.CacheDefeatEnabled && config.CacheDefeatDistanceSectors <= 0)
            throw new ArgumentOutOfRangeException(nameof(config), config.CacheDefeatDistanceSectors,
                $"{nameof(RippingConfiguration.CacheDefeatDistanceSectors)} must be positive when cache defeat is enabled.");
    }
}
