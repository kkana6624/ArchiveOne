using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Orchestrates the ripping and encoding pipeline.
/// Supports parallel encoding to multiple formats simultaneously.
/// </summary>
public interface IRippingPipeline
{
    /// <summary>
    /// Rips a track from CD and encodes it to one or more formats simultaneously.
    /// </summary>
    /// <param name="track">The track to rip.</param>
    /// <param name="outputPaths">
    /// Dictionary mapping each encoder to its output file path.
    /// Key: Encoder instance, Value: Output file path.
    /// </param>
    /// <param name="progress">Progress reporter for the entire pipeline.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result indicating success or failure.</returns>
    /// <remarks>
    /// This method implements the "Read Once, Encode Many" strategy:
    /// - Audio data is read from the CD once
    /// - Data is streamed to multiple encoders in parallel
    /// - Progress is reported for both ripping and each encoding operation
    /// </remarks>
    Task<Result> RipAndEncodeTrackAsync(
        Track track,
        IReadOnlyDictionary<IEncoder, string> outputPaths,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
