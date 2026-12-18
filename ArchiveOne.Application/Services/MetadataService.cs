using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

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
        return Domain.Services.DiscIdCalculator.Calculate(disc);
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
        IReadOnlyList<Track> tracks,
        IReadOnlyDictionary<int, Guid>? existingArchiveOneIds = null,
        int? firstTrackNumber = null)
    {
        var metadataList = new List<TrackMetadata>();
        var firstNumber = firstTrackNumber ?? (tracks.Count > 0 ? tracks.Min(t => t.Number) : 1);

        for (int i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];

            // UUID anchor: a track keeps its identity across release changes
            var archiveOneId = existingArchiveOneIds != null
                && existingArchiveOneIds.TryGetValue(track.Number, out var existingId)
                && existingId != Guid.Empty
                    ? existingId
                    : Guid.NewGuid();

            // Match by position so a missing or reordered recording cannot shift later tracks
            // MusicBrainz medium positions start at 1 whatever the TOC numbering
            var position = track.Number - firstNumber + 1;
            var recording = release.Recordings.FirstOrDefault(r => r.Position == position);
            if (recording == null)
            {
                // The release has no recording at this track's position
                metadataList.Add(TrackMetadata.ForMissingRecording(
                    release,
                    archiveOneId,
                    trackNumber: track.Number,
                    totalTracks: tracks.Count));
                continue;
            }

            metadataList.Add(TrackMetadata.FromRecording(
                recording,
                release,
                archiveOneId,
                trackNumber: track.Number,
                totalTracks: tracks.Count));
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
}
