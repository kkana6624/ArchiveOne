using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// ViewModel wrapper for MusicBrainz Release entity.
/// Provides UI-friendly properties for ComboBox display.
/// </summary>
public partial class ReleaseViewModel : ObservableObject
{
    /// <summary>
    /// Gets the underlying Release entity.
    /// </summary>
    public Release Release { get; }

    /// <summary>
    /// Gets the release title.
    /// </summary>
    public string Title => Release.Title;

    /// <summary>
    /// Gets the artist name.
    /// </summary>
    public string Artist => Release.Artist;

    /// <summary>
    /// Gets the formatted release date.
    /// </summary>
    public string ReleaseDate => Release.ReleaseDate?.ToString("yyyy-MM-dd") ?? "Unknown";

    /// <summary>
    /// Gets the release country.
    /// </summary>
    public string Country => Release.Country ?? "Unknown";

    /// <summary>
    /// Gets the barcode (EAN/UPC).
    /// </summary>
    public string Barcode => Release.Barcode ?? "N/A";

    /// <summary>
    /// Gets the number of tracks in this release.
    /// </summary>
    public int TrackCount => Release.Recordings.Count;

    /// <summary>
    /// Gets the MusicBrainz Release ID (MBID).
    /// </summary>
    public string ReleaseId => Release.Id;

    /// <summary>
    /// Gets a display-friendly text for ComboBox binding.
    /// Format: "Title - Artist (Date, Country)"
    /// </summary>
    public string DisplayText => 
        $"{Title} - {Artist} ({ReleaseDate}, {Country})";

    /// <summary>
    /// Initializes a new instance of the ReleaseViewModel class.
    /// </summary>
    /// <param name="release">The MusicBrainz release entity.</param>
    /// <exception cref="ArgumentNullException">Thrown when release is null.</exception>
    public ReleaseViewModel(Release release)
    {
        Release = release ?? throw new ArgumentNullException(nameof(release));
    }

    /// <summary>
    /// Returns a string representation of this release.
    /// </summary>
    public override string ToString() => DisplayText;
}
