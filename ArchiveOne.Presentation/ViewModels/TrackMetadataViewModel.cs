using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// ViewModel wrapper for TrackMetadata entity.
/// Exposes the editable title, artist and album; every other field is carried over unchanged.
/// </summary>
public partial class TrackMetadataViewModel : ObservableObject
{
    private readonly TrackMetadata _original;
    public string TitleAutomationId => $"EditTitle{TrackNumber}";
    public string ArtistAutomationId => $"EditArtist{TrackNumber}";
    public string AlbumAutomationId => $"EditAlbum{TrackNumber}";

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Artist { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Album { get; set; } = string.Empty;

    /// <summary>
    /// Gets the track number.
    /// </summary>
    public int TrackNumber => _original.TrackNumber;

    /// <summary>
    /// Gets the ArchiveOne UUID anchor of the track.
    /// </summary>
    public Guid ArchiveOneId => _original.ArchiveOneId;

    /// <summary>
    /// Gets the track number in display format (e.g., "01").
    /// </summary>
    public string TrackNumberDisplay => TrackNumber.ToString("D2");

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
    }

    /// <summary>
    /// Converts this ViewModel back to a TrackMetadata entity.
    /// </summary>
    /// <returns>The source TrackMetadata with the edited title, artist and album.</returns>
    public TrackMetadata ToTrackMetadata() => _original with { Title = Title, Artist = Artist, Album = Album };
}
