namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents metadata for a single audio track.
/// </summary>
public record TrackMetadata
{
    /// <summary>
    /// Gets the track title.
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// Gets the artist name.
    /// </summary>
    public required string Artist { get; init; }

    /// <summary>
    /// Gets the album title.
    /// </summary>
    public required string Album { get; init; }

    /// <summary>
    /// Gets the album artist (may differ from track artist).
    /// </summary>
    public string? AlbumArtist { get; init; }

    /// <summary>
    /// Gets the track number.
    /// </summary>
    public required int TrackNumber { get; init; }

    /// <summary>
    /// Gets the total number of tracks on the album.
    /// </summary>
    public int? TotalTracks { get; init; }

    /// <summary>
    /// Gets the disc number (for multi-disc releases).
    /// </summary>
    public int? DiscNumber { get; init; }

    /// <summary>
    /// Gets the total number of discs in the release.
    /// </summary>
    public int? TotalDiscs { get; init; }

    /// <summary>
    /// Gets the release year.
    /// </summary>
    public int? Year { get; init; }

    /// <summary>
    /// Gets the genre.
    /// </summary>
    public string? Genre { get; init; }

    /// <summary>
    /// Gets the track duration.
    /// </summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>
    /// Gets the ArchiveOne unique identifier (UUID).
    /// This is used for the "Anchor & Embed" strategy to track files even when moved.
    /// </summary>
    public required Guid ArchiveOneId { get; init; }

    /// <summary>
    /// Gets the MusicBrainz recording ID (UUID).
    /// </summary>
    public string? MusicBrainzRecordingId { get; init; }

    /// <summary>
    /// Gets the MusicBrainz release ID (UUID).
    /// </summary>
    public string? MusicBrainzReleaseId { get; init; }

    /// <summary>
    /// Gets the MusicBrainz artist ID (UUID).
    /// </summary>
    public string? MusicBrainzArtistId { get; init; }

    /// <summary>
    /// Gets the ISRC (International Standard Recording Code).
    /// </summary>
    public string? Isrc { get; init; }

    /// <summary>
    /// Gets the barcode (EAN/UPC) of the release.
    /// </summary>
    public string? Barcode { get; init; }

    /// <summary>
    /// Gets the catalog number.
    /// </summary>
    public string? CatalogNumber { get; init; }

    /// <summary>
    /// Gets the label/publisher name.
    /// </summary>
    public string? Label { get; init; }

    /// <summary>
    /// Gets additional comments or notes.
    /// </summary>
    public string? Comment { get; init; }

    /// <summary>
    /// Creates TrackMetadata from a MusicBrainz Recording and Release.
    /// </summary>
    /// <param name="recording">The recording the track corresponds to.</param>
    /// <param name="release">The release the recording belongs to.</param>
    /// <param name="archiveOneId">The ArchiveOne UUID to embed in the file.</param>
    /// <param name="trackNumber">
    /// The track number on the physical disc. Defaults to <see cref="Recording.Position"/>.
    /// </param>
    /// <param name="totalTracks">
    /// The number of tracks on the physical disc. Defaults to the number of recordings on the release.
    /// </param>
    /// <remarks>
    /// When the recording has no artist credit, the release artist is used.
    /// </remarks>
    public static TrackMetadata FromRecording(
        Recording recording,
        Release release,
        Guid archiveOneId,
        int? trackNumber = null,
        int? totalTracks = null)
    {
        return new TrackMetadata
        {
            Title = recording.Title,
            Artist = string.IsNullOrWhiteSpace(recording.Artist) ? release.Artist : recording.Artist,
            Album = release.Title,
            AlbumArtist = release.Artist,
            TrackNumber = trackNumber ?? recording.Position,
            TotalTracks = totalTracks ?? release.Recordings.Count,
            DiscNumber = recording.DiscNumber,
            TotalDiscs = release.TotalDiscs,
            Year = release.ReleaseDate?.Year,
            Duration = recording.Duration,
            ArchiveOneId = archiveOneId,
            MusicBrainzRecordingId = recording.Id,
            MusicBrainzReleaseId = release.Id,
            Isrc = recording.Isrc,
            Barcode = release.Barcode,
            CatalogNumber = release.CatalogNumber,
            Label = release.Label
        };
    }

    /// <summary>
    /// Creates TrackMetadata for a disc track that has no corresponding recording on the
    /// release (the release lists fewer recordings than the disc has tracks).
    /// Release-level fields are taken from <paramref name="release"/> as in
    /// <see cref="FromRecording"/>; the title is a "Track n" placeholder and the
    /// recording-level fields (recording ID, ISRC, duration) are left empty.
    /// </summary>
    /// <param name="release">The release the disc belongs to.</param>
    /// <param name="archiveOneId">The ArchiveOne UUID to embed in the file.</param>
    /// <param name="trackNumber">The track number on the physical disc.</param>
    /// <param name="totalTracks">The number of tracks on the physical disc.</param>
    public static TrackMetadata ForMissingRecording(
        Release release,
        Guid archiveOneId,
        int trackNumber,
        int totalTracks)
    {
        return new TrackMetadata
        {
            Title = $"Track {trackNumber}",
            Artist = release.Artist,
            Album = release.Title,
            AlbumArtist = release.Artist,
            TrackNumber = trackNumber,
            TotalTracks = totalTracks,
            DiscNumber = release.DiscNumber,
            TotalDiscs = release.TotalDiscs,
            Year = release.ReleaseDate?.Year,
            ArchiveOneId = archiveOneId,
            MusicBrainzReleaseId = release.Id,
            Barcode = release.Barcode,
            CatalogNumber = release.CatalogNumber,
            Label = release.Label
        };
    }
}
