using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Service for secure CD ripping with error detection and retry logic.
/// </summary>
public interface ISecureRipperService
{
    /// <summary>
    /// Reads audio data from a track with secure ripping techniques.
    /// </summary>
    /// <param name="track">The track to rip.</param>
    /// <param name="progress">Progress reporter for tracking ripping status.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the raw audio data or an error.</returns>
    /// <remarks>
    /// This method uses different strategies based on drive capabilities:
    /// - C2 Error Detection: Uses hardware-level error detection (if supported)
    /// - Multiple-Read Verification: Reads sectors multiple times and uses majority voting
    /// 
    /// The method also implements:
    /// - Automatic retry on read errors
    /// - Fallback to smaller chunk sizes if bulk reads fail
    /// - Progress reporting with C2 support information
    /// </remarks>
    Task<Result<byte[]>> ReadTrackSecurelyAsync(
        Track track,
        IProgress<RippingProgress>? progress = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Streams audio data from a track with secure ripping techniques.
    /// This method yields chunks as they are read from the CD, enabling true streaming.
    /// </summary>
    /// <param name="track">The track to rip.</param>
    /// <param name="progress">Progress reporter for tracking ripping status.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An async enumerable of audio data chunks.</returns>
    /// <remarks>
    /// This is the preferred method for pipeline processing as it enables:
    /// - True streaming without buffering the entire track
    /// - Earlier encoding start (encoding can begin while still reading)
    /// - Lower memory usage
    /// - Better parallelism between reading and encoding
    /// </remarks>
    IAsyncEnumerable<ReadOnlyMemory<byte>> StreamTrackSecurelyAsync(
        Track track,
        IProgress<RippingProgress>? progress = null,
        CancellationToken cancellationToken = default
    );
}
