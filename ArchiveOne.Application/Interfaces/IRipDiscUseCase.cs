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
    /// <param name="readOffset">
    /// The drive read offset, or null when it is not set for the drive. Not set is read with
    /// offset 0, but stays distinct from 0: such a rip is not verified with AccurateRip
    /// (ADR 003 section 2.3). A non-zero offset requires <paramref name="disc"/>.
    /// </param>
    /// <returns>
    /// One AccurateRip verification report per ripped track, or the first failure. Every
    /// verdict, mismatch included, still saves the files (ADR 003 decision 4). Without
    /// <paramref name="disc"/>, no checksum is computed.
    /// </returns>
    Task<Result<RipDiscReport>> ExecuteAsync(
        CdDriveInfo driveInfo,
        IEnumerable<Track> tracks,
        IEnumerable<EncoderSettings> encoderSettings,
        string outputDirectory,
        IProgress<(int TrackNumber, PipelineProgress Progress)>? progress,
        CancellationToken ct,
        IReadOnlyDictionary<int, TrackMetadata>? metadata = null,
        Disc? disc = null,
        ReadOffset? readOffset = null);
}
