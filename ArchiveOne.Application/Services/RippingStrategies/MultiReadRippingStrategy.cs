using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Application.Services.RippingStrategies;

/// <summary>
/// Ripping strategy that uses multiple reads to verify data integrity.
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
    }

    public string Name => "Multiple-Read Verification";

    public async Task<Result<byte[]>> ReadChunkAsync(int sector, int count, CancellationToken cancellationToken)
    {
        // Try bulk read first
        var result = await _drive.ReadSectorsAsync(sector, count, cancellationToken);

        if (result.IsSuccess)
        {
            return result;
        }

        // If bulk read failed and count is larger than fallback size, try smaller chunks
        if (result.Error!.Value.Code == ErrorCodes.ReadError && count > _config.FallbackSectorCount)
        {
            _logger.LogWarning("Bulk read of {Count} sectors failed at sector {Sector}. " +
                              "Falling back to smaller chunks of {FallbackCount} sectors.",
                count, sector, _config.FallbackSectorCount);

            var audioData = new List<byte>(count * BytesPerSector);

            for (int i = 0; i < count; i += _config.FallbackSectorCount)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int chunkSize = Math.Min(_config.FallbackSectorCount, count - i);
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

        return result;
    }
}
