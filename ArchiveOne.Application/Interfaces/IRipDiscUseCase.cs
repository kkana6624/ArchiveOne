using ArchiveOne.Application.DTOs;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Use case for ripping disc tracks to multiple formats.
/// </summary>
public interface IRipDiscUseCase
{
    /// <summary>
    /// Executes the ripping operation for selected tracks.
    /// </summary>
    /// <param name="driveInfo">CD drive information.</param>
    /// <param name="tracks">Tracks to rip.</param>
    /// <param name="encoderSettings">Encoder configurations.</param>
    /// <param name="outputDirectory">Output directory path.</param>
    /// <param name="progress">Progress reporter.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <param name="metadata">Tags to write, by track number.</param>
    /// <param name="disc">
    /// The whole disc the tracks belong to. It gives the readable bounds of offset-corrected
    /// reads (ADR 003 section 3.3). When null, the tracks are read exactly over their TOC
    /// ranges with offset 0 (<see cref="OffsetReadContext.None"/>).
    /// </param>
    /// <returns>Result of the operation.</returns>
    Task<Result> ExecuteAsync(
        CdDriveInfo driveInfo,
        IEnumerable<Track> tracks,
        IEnumerable<EncoderSettings> encoderSettings,
        string outputDirectory,
        IProgress<(int TrackNumber, PipelineProgress Progress)>? progress,
        CancellationToken ct,
        IReadOnlyDictionary<int, TrackMetadata>? metadata = null,
        Disc? disc = null);
}
