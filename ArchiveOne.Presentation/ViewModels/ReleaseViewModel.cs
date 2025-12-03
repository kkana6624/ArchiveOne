using CommunityToolkit.Mvvm.ComponentModel;
using ArchiveOne.Domain.Entities;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Dispatching;
using System.IO;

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
    /// Gets the cover art image.
    /// </summary>
    [ObservableProperty]
    private BitmapImage? _coverArtImage;

    /// <summary>
    /// Gets the raw cover art bytes for persistence.
    /// </summary>
    public byte[]? CoverArtBytes { get; private set; }

    /// <summary>
    /// Gets a display-friendly text for ComboBox binding.
    /// Format: "Title - Artist (Date, Country)"
    /// </summary>
    public string DisplayText => 
        $"{Title} - {Artist} ({ReleaseDate}, {Country})";

    private readonly DispatcherQueue? _dispatcherQueue;

    /// <summary>
    /// Initializes a new instance of the ReleaseViewModel class.
    /// </summary>
    /// <param name="release">The MusicBrainz release entity.</param>
    /// <exception cref="ArgumentNullException">Thrown when release is null.</exception>
    public ReleaseViewModel(Release release)
    {
        Release = release ?? throw new ArgumentNullException(nameof(release));
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
    }

    /// <summary>
    /// Returns a string representation of this release.
    /// </summary>
    public override string ToString() => DisplayText;

    /// <summary>
    /// Sets the cover art image from byte array.
    /// Runs on the UI thread.
    /// </summary>
    /// <param name="imageData">The image data.</param>
    public async Task SetCoverArtAsync(byte[] imageData)
    {
        if (imageData == null || imageData.Length == 0)
            return;

        // Cache raw bytes immediately (thread-safe)
        CoverArtBytes = imageData;

        void LoadImage()
        {
            try
            {
                using var ms = new MemoryStream(imageData);
                var bitmap = new BitmapImage();
                bitmap.SetSource(ms.AsRandomAccessStream());
                CoverArtImage = bitmap;
            }
            catch (Exception)
            {
                System.Diagnostics.Debug.WriteLine("Failed to set cover art");
            }
        }

        // Use cached dispatcher if available, otherwise try to get current
        var dispatcher = _dispatcherQueue ?? DispatcherQueue.GetForCurrentThread();

        if (dispatcher != null && !dispatcher.HasThreadAccess)
        {
            dispatcher.TryEnqueue(LoadImage);
        }
        else
        {
            // If we are here, either:
            // 1. We are on the UI thread (HasThreadAccess == true) -> Safe to execute.
            // 2. We are on a background thread AND dispatcher is null -> Unsafe, but nothing we can do without a reference.
            //    This case implies the ViewModel was created on a background thread (unlikely for UI objects)
            //    or something is very wrong. We proceed to execute, which might throw RPC_E_WRONG_THREAD.
            LoadImage();
        }

        await Task.CompletedTask;
    }
}
