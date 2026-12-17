using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// ViewModel wrapper for TrackMetadata entity.
/// Provides editable properties for metadata display and editing.
/// </summary>
public partial class TrackMetadataViewModel : ObservableObject
{
    private TrackMetadata? _original;
    public string TitleAutomationId => $"EditTitle{TrackNumber}";
    public string ArtistAutomationId => $"EditArtist{TrackNumber}";
    public string AlbumAutomationId => $"EditAlbum{TrackNumber}";
    // Standard metadata properties (editable)
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Artist { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Album { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? AlbumArtist { get; set; }

    [ObservableProperty]
    public partial int TrackNumber { get; set; }

    [ObservableProperty]
    public partial int? TotalTracks { get; set; }

    [ObservableProperty]
    public partial int? Year { get; set; }

    [ObservableProperty]
    public partial string? Genre { get; set; }

    [ObservableProperty]
    public partial TimeSpan? Duration { get; set; }

    [ObservableProperty]
    public partial string? Comment { get; set; }

    // UUID Anchor System properties (read-only display)
    [ObservableProperty]
    public partial Guid ArchiveOneId { get; set; }

    [ObservableProperty]
    public partial string? MusicBrainzRecordingId { get; set; }

    [ObservableProperty]
    public partial string? MusicBrainzReleaseId { get; set; }

    [ObservableProperty]
    public partial string? Isrc { get; set; }

    [ObservableProperty]
    public partial string? Barcode { get; set; }

    /// <summary>
    /// Gets the ArchiveOne UUID in display format (with dashes).
    /// </summary>
    public string ArchiveOneIdDisplay => ArchiveOneId.ToString("D");

    /// <summary>
    /// Gets the track number in display format (e.g., "Track 01").
    /// </summary>
    public string TrackNumberDisplay => TrackNumber.ToString("D2");

    /// <summary>
    /// Gets the duration in display format (mm:ss).
    /// </summary>
    public string DurationDisplay => 
        Duration.HasValue ? $"{Duration.Value:mm\\:ss}" : "Unknown";

    /// <summary>
    /// Initializes a new instance of the TrackMetadataViewModel class.
    /// </summary>
    public TrackMetadataViewModel()
    {
        // Default constructor for designer/testing
    }

    /// <summary>
    /// Initializes a new instance of the TrackMetadataViewModel class from a TrackMetadata entity.
    /// </summary>
    /// <param name="metadata">The source TrackMetadata entity.</param>
    public TrackMetadataViewModel(TrackMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        _original = metadata;
        Title = metadata.Title;
        Artist = metadata.Artist;
        Album = metadata.Album;
        AlbumArtist = metadata.AlbumArtist;
        TrackNumber = metadata.TrackNumber;
        TotalTracks = metadata.TotalTracks;
        Year = metadata.Year;
        Genre = metadata.Genre;
        Duration = metadata.Duration;
        Comment = metadata.Comment;

        // UUID Anchor System properties
        ArchiveOneId = metadata.ArchiveOneId;
        MusicBrainzRecordingId = metadata.MusicBrainzRecordingId;
        MusicBrainzReleaseId = metadata.MusicBrainzReleaseId;
        Isrc = metadata.Isrc;
        Barcode = metadata.Barcode;
    }

    /// <summary>
    /// Converts this ViewModel back to a TrackMetadata entity.
    /// </summary>
    /// <returns>A TrackMetadata entity with current property values.</returns>
    public TrackMetadata ToTrackMetadata()
    {
        return (_original ?? new TrackMetadata { Title = Title, Artist = Artist, Album = Album, TrackNumber = TrackNumber, ArchiveOneId = ArchiveOneId }) with
        {
            Title = Title,
            Artist = Artist,
            Album = Album,
            AlbumArtist = AlbumArtist,
            TrackNumber = TrackNumber,
            TotalTracks = TotalTracks,
            Year = Year,
            Genre = Genre,
            Duration = Duration,
            Comment = Comment,

            // UUID Anchor System properties
            ArchiveOneId = ArchiveOneId,
            MusicBrainzRecordingId = MusicBrainzRecordingId,
            MusicBrainzReleaseId = MusicBrainzReleaseId,
            Isrc = Isrc,
            Barcode = Barcode
        };
    }

    /// <summary>
    /// Returns a string representation of this track metadata.
    /// </summary>
    public override string ToString() => 
        $"{TrackNumberDisplay}: {Title} - {Artist} ({DurationDisplay})";
}
