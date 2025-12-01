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
        if (disc.Tracks.Count == 0)
        {
            throw new ArgumentException("Disc must contain at least one track", nameof(disc));
        }

        var audioTracks = disc.Tracks.Where(t => t.IsAudioTrack).ToList();
        if (audioTracks.Count == 0)
        {
            throw new ArgumentException("Disc must contain at least one audio track", nameof(disc));
        }

        // MusicBrainz DiscID calculation
        // Format: first_track last_track leadout_offset track1_offset track2_offset ...
        
        int firstTrack = audioTracks.First().Number;
        int lastTrack = audioTracks.Last().Number;
        
        // Lead-out is the end of the last track + 150 (2-second gap)
        int leadOutOffset = audioTracks.Last().EndFrame + 150;

        // Build the string to hash
        var sb = new StringBuilder();
        sb.AppendFormat("{0:X2} {1:X2} {2:X8}", firstTrack, lastTrack, leadOutOffset);

        // Add offset for each track (up to 99 tracks)
        for (int i = 0; i < Math.Min(99, audioTracks.Count); i++)
        {
            sb.AppendFormat(" {0:X8}", audioTracks[i].StartFrame + 150); // +150 for pregap
        }

        // Pad with zeros if less than 99 tracks
        for (int i = audioTracks.Count; i < 99; i++)
        {
            sb.Append(" 00000000");
        }

        // Calculate SHA-1 hash
        var input = sb.ToString();
        var inputBytes = Encoding.ASCII.GetBytes(input);
        var hashBytes = SHA1.HashData(inputBytes);

        // Convert to Base64 (URL-safe)
        var base64 = Convert.ToBase64String(hashBytes)
            .Replace('+', '.')
            .Replace('/', '_')
            .Replace('=', '-');

        return base64;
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
                Artist = release.Artist,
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
