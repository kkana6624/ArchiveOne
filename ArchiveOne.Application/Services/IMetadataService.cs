using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Services;

/// <summary>
/// Service for retrieving and managing metadata from MusicBrainz.
/// This service orchestrates metadata lookup, track metadata creation, and cover art retrieval.
/// </summary>
public interface IMetadataService
{
    /// <summary>
    /// Calculates the MusicBrainz DiscID from disc TOC information.
    /// </summary>
    /// <param name="disc">The disc with TOC information.</param>
    /// <returns>The MusicBrainz DiscID string.</returns>
    string CalculateDiscId(Disc disc);

    /// <summary>
    /// Searches MusicBrainz by DiscID and returns matching releases.
    /// </summary>
    /// <param name="discId">The MusicBrainz DiscID to search for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing a list of matching releases, or an error.</returns>
    Task<Result<IReadOnlyList<Release>>> SearchByDiscIdAsync(
        string discId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates TrackMetadata objects from a Release and Track information.
    /// A track keeps the ArchiveOne UUID it already has (UUID anchor), so switching
    /// to another release does not change its identity; only tracks without one get a new UUID.
    /// A track matches the recording at medium position track number - first track number + 1,
    /// because MusicBrainz positions start at 1 whatever the TOC numbering.
    /// </summary>
    /// <param name="release">The MusicBrainz release information.</param>
    /// <param name="tracks">The list of tracks from the disc.</param>
    /// <param name="existingArchiveOneIds">The UUIDs the tracks already have, keyed by track number.</param>
    /// <param name="firstTrackNumber">
    /// The disc's first TOC track number, counting a leading data track (as the Disc ID does).
    /// When null, the lowest number in <paramref name="tracks"/> is used.
    /// </param>
    /// <returns>A list of TrackMetadata with populated MusicBrainz IDs and anchored UUIDs.</returns>
    IReadOnlyList<TrackMetadata> CreateTrackMetadata(
        Release release,
        IReadOnlyList<Track> tracks,
        IReadOnlyDictionary<int, Guid>? existingArchiveOneIds = null,
        int? firstTrackNumber = null);

    /// <summary>
    /// Gets cover art image data for a release.
    /// </summary>
    /// <param name="releaseId">The MusicBrainz release ID (MBID).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the image data as a byte array, or an error.</returns>
    Task<Result<byte[]>> GetCoverArtAsync(
        string releaseId,
        CancellationToken cancellationToken = default);
}
