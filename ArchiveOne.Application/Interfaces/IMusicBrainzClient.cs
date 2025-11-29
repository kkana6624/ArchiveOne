using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Application.Interfaces;

/// <summary>
/// Interface for MusicBrainz web service client.
/// </summary>
/// <remarks>
/// MusicBrainz API documentation: https://musicbrainz.org/doc/MusicBrainz_API
/// Rate limit: 1 request per second (average), burst up to 50 requests per 10 seconds.
/// </remarks>
public interface IMusicBrainzClient
{
    /// <summary>
    /// Looks up a release by its DiscID.
    /// </summary>
    /// <param name="discId">The MusicBrainz DiscID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing a list of matching releases, or an error.</returns>
    Task<Result<IReadOnlyList<Release>>> LookupDiscAsync(
        string discId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets cover art URLs for a release.
    /// </summary>
    /// <param name="releaseId">The MusicBrainz release ID (MBID).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the front cover art URL, or an error.</returns>
    Task<Result<string>> GetCoverArtUrlAsync(
        string releaseId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads cover art image data.
    /// </summary>
    /// <param name="coverArtUrl">The cover art URL.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A Result containing the image data as a byte array, or an error.</returns>
    Task<Result<byte[]>> DownloadCoverArtAsync(
        string coverArtUrl,
        CancellationToken cancellationToken = default);
}
