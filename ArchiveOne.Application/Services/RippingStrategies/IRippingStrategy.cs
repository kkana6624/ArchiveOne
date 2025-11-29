using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Services.RippingStrategies;

/// <summary>
/// Defines a strategy for reading audio data from a CD track.
/// </summary>
public interface IRippingStrategy
{
    /// <summary>
    /// Gets the name of the strategy.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Reads a chunk of sectors from the track.
    /// </summary>
    /// <param name="sector">The starting sector.</param>
    /// <param name="count">The number of sectors to read.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The read data or an error.</returns>
    Task<Result<byte[]>> ReadChunkAsync(int sector, int count, CancellationToken cancellationToken);
}
