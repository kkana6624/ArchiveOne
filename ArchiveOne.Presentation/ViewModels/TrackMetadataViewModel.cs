using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// ViewModel wrapper for TrackMetadata entity.
/// Provides editable properties for metadata display and editing.
/// </summary>
public partial class TrackMetadataViewModel : ObservableObject
{
    // Standard metadata properties (editable)
    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _artist = string.Empty;

    [ObservableProperty]
    private string _album = string.Empty;

    [ObservableProperty]
    private string? _albumArtist;

    [ObservableProperty]
    private int _trackNumber;

    [ObservableProperty]
    private int? _totalTracks;

    [ObservableProperty]
    private int? _year;

    [ObservableProperty]
    private string? _genre;

    [ObservableProperty]
    private TimeSpan? _duration;

    [ObservableProperty]
    private string? _comment;

    // UUID Anchor System properties (read-only display)
    [ObservableProperty]
    private Guid _archiveOneId;

    [ObservableProperty]
    private string? _musicBrainzRecordingId;

    [ObservableProperty]
    private string? _musicBrainzReleaseId;

    [ObservableProperty]
    private string? _isrc;

    [ObservableProperty]
    private string? _barcode;

    /// <summary>
    /// Gets the ArchiveOne UUID in display format (with dashes).
    /// </summary>
    public string ArchiveOneIdDisplay => ArchiveOneId.ToString("D");

    /// <summary>
    /// Gets the track number in display format (e.g., "Track 01").
    /// </summary>
    public string TrackNumberDisplay => $"Track {TrackNumber:D2}";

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
        return new TrackMetadata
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
