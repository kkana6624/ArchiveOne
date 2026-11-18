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
    /// <returns>Result of the operation.</returns>
    Task<Result> ExecuteAsync(
        CdDriveInfo driveInfo,
        IEnumerable<Track> tracks,
        IEnumerable<EncoderSettings> encoderSettings,
        string outputDirectory,
        IProgress<(int TrackNumber, PipelineProgress Progress)>? progress,
        CancellationToken ct,
        IReadOnlyDictionary<int, TrackMetadata>? metadata = null);
}
