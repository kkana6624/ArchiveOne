using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using System.Security.Cryptography;
using System.Text;

namespace ArchiveOne.Application.Services;

/// <summary>
/// Service for retrieving and managing metadata from MusicBrainz.
/// Orchestrates metadata lookup, track metadata creation, and cover art retrieval.
/// </summary>
public sealed class MetadataService : IMetadataService
{
    private readonly IMusicBrainzClient _musicBrainzClient;

    /// <summary>
    /// Initializes a new instance of the <see cref="MetadataService"/> class.
    /// </summary>
    /// <param name="musicBrainzClient">The MusicBrainz client.</param>
    public MetadataService(IMusicBrainzClient musicBrainzClient)
    {
        _musicBrainzClient = musicBrainzClient ?? throw new ArgumentNullException(nameof(musicBrainzClient));
    }

    /// <summary>
    /// Calculates the MusicBrainz Disc ID for the given disc.
    /// </summary>
    /// <param name="disc">The disc information.</param>
    /// <returns>The calculated Disc ID.</returns>
    /// <exception cref="ArgumentException">Thrown when the disc does not contain audio tracks.</exception>
    public string CalculateDiscId(Disc disc)
    {
        // Delegate to Domain layer implementation
        var discId = Domain.Services.DiscIdCalculator.Calculate(disc);
        
        // Debug logging
        System.Diagnostics.Debug.WriteLine($"[MetadataService] Calculated DiscID: {discId}");
        
        return discId;
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Release>>> SearchByDiscIdAsync(
        string discId,
        CancellationToken cancellationToken = default)
    {
        // Delegate to MusicBrainzClient
        return await _musicBrainzClient.LookupDiscAsync(discId, cancellationToken);
    }

    /// <inheritdoc/>
    public IReadOnlyList<TrackMetadata> CreateTrackMetadata(
        Release release,
        IReadOnlyList<Track> tracks)
    {
        var metadataList = new List<TrackMetadata>();

        for (int i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];
            
            // Find corresponding recording
            var recording = release.Recordings.ElementAtOrDefault(i);
            if (recording == null)
            {
                // If no recording found, create minimal metadata
                metadataList.Add(CreateMinimalMetadata(release, track));
                continue;
            }

            // Create TrackMetadata from Recording
            var metadata = new TrackMetadata
            {
                Title = recording.Title,
                Artist = string.IsNullOrWhiteSpace(recording.Artist) ? release.Artist : recording.Artist,
                DiscNumber = recording.DiscNumber,
                TotalDiscs = release.TotalDiscs,
                Isrc = recording.Isrc,
                Album = release.Title,
                AlbumArtist = release.Artist,
                TrackNumber = track.Number,
                TotalTracks = tracks.Count,
                Year = release.ReleaseDate?.Year,
                Duration = recording.Duration,
                ArchiveOneId = Guid.NewGuid(), // Generate unique UUID
                MusicBrainzRecordingId = recording.Id,
                MusicBrainzReleaseId = release.Id,
                Barcode = release.Barcode
            };

            metadataList.Add(metadata);
        }

        return metadataList.AsReadOnly();
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> GetCoverArtAsync(
        string releaseId,
        CancellationToken cancellationToken = default)
    {
        // Get cover art URL
        var urlResult = await _musicBrainzClient.GetCoverArtUrlAsync(releaseId, cancellationToken);
        
        if (urlResult.IsFailure)
        {
            return Result<byte[]>.Failure(urlResult.Error!.Value);
        }

        // Download cover art
        return await _musicBrainzClient.DownloadCoverArtAsync(urlResult.Value, cancellationToken);
    }

    /// <summary>
    /// Creates minimal metadata when no recording information is available.
    /// </summary>
    private static TrackMetadata CreateMinimalMetadata(Release release, Track track)
    {
        return new TrackMetadata
        {
            Title = $"Track {track.Number}",
            Artist = release.Artist,
            Album = release.Title,
            AlbumArtist = release.Artist,
            TrackNumber = track.Number,
            Year = release.ReleaseDate?.Year,
            ArchiveOneId = Guid.NewGuid(),
            MusicBrainzReleaseId = release.Id,
            Barcode = release.Barcode
        };
    }
}
