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
    /// Gets the cover art image data.
    /// </summary>
    public byte[]? CoverArt { get; init; }

    /// <summary>
    /// Creates TrackMetadata from a Recording and Release.
    /// </summary>
    public static TrackMetadata FromRecording(Recording recording, Release release, Guid archiveOneId)
    {
        return new TrackMetadata
        {
            Title = recording.Title,
            Artist = recording.Artist,
            Album = release.Title,
            AlbumArtist = release.Artist,
            TrackNumber = recording.Position,
            TotalTracks = release.Recordings.Count,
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
}
