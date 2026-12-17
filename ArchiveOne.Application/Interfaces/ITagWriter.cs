using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Interface for writing metadata tags to audio files.
/// </summary>
public interface ITagWriter
{
    /// <summary>
    /// Writes metadata tags to an audio file.
    /// </summary>
    /// <param name="filePath">The path to the audio file.</param>
    /// <param name="metadata">The metadata to write.</param>
    /// <returns>A Result indicating success or failure.</returns>
    Result WriteMetadata(string filePath, TrackMetadata metadata);

    /// <summary>
    /// Reads metadata tags from an audio file.
    /// </summary>
    /// <param name="filePath">The path to the audio file.</param>
    /// <returns>
    /// A Result containing the metadata, or an error. A successful result always
    /// carries a non-empty <see cref="TrackMetadata.ArchiveOneId"/>: when the file
    /// has no (or an unparsable) ArchiveOne UUID, the read fails with
    /// <see cref="ErrorCodes.NoArchiveOneId"/> instead of returning
    /// <see cref="Guid.Empty"/>.
    /// </returns>
    Result<TrackMetadata> ReadMetadata(string filePath);

    /// <summary>
    /// Gets the supported file extensions for this tag writer.
    /// </summary>
    IReadOnlyList<string> SupportedExtensions { get; }
}
