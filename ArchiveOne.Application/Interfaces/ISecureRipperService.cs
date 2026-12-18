using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Service for secure CD ripping with error detection and retry logic.
/// </summary>
public interface ISecureRipperService
{
    /// <summary>
    /// Streams audio data from a track with secure ripping techniques.
    /// This method yields chunks as they are read from the CD, enabling true streaming.
    /// </summary>
    /// <param name="track">The track to rip.</param>
    /// <param name="readContext">
    /// The drive read offset and the readable bounds of the disc (ADR 003 section 3).
    /// The output is the track shifted by the offset, with exactly the TOC length; samples
    /// outside the bounds are zero and are never read. <see cref="OffsetReadContext.None"/>
    /// reads exactly the TOC range. With a non-zero offset, chunks hold whole samples but not
    /// necessarily whole sectors; together they are exactly the TOC length.
    /// </param>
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
        OffsetReadContext readContext,
        IProgress<RippingProgress>? progress = null,
        CancellationToken cancellationToken = default
    );
}
