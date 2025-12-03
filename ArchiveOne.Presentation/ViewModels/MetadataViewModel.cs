using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Services;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// ViewModel for metadata search and management.
/// Integrates with Phase 6 IMetadataService for MusicBrainz lookup and UUID generation.
/// </summary>
public partial class MetadataViewModel : ObservableObject
{
    private readonly IMetadataService _metadataService;
    private readonly ILogger<MetadataViewModel> _logger;

    // Input properties
    [ObservableProperty]
    private string _discId = string.Empty;

    // Common Album Tags properties
    [ObservableProperty]
    private string _albumTitleInput = string.Empty;

    [ObservableProperty]
    private string _albumArtistInput = string.Empty;

    [ObservableProperty]
    private string _yearInput = string.Empty;

    [ObservableProperty]
    private string _genreInput = string.Empty;

    private Disc? _currentDisc;

    public event EventHandler<MetadataConfirmedEventArgs>? MetadataConfirmed;
    public event EventHandler? EditCancelled;

    // Search results
    [ObservableProperty]
    private ObservableCollection<ReleaseViewModel> _searchResults = new();

    [ObservableProperty]
    private ReleaseViewModel? _selectedRelease;

    // Generated metadata
    [ObservableProperty]
    private ObservableCollection<TrackMetadataViewModel> _trackMetadata = new();

    // UI state
    [ObservableProperty]
    private bool _isSearching;

    [ObservableProperty]
    private bool _isLoadingCoverArt;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    /// <summary>
    /// Initializes a new instance of the MetadataViewModel class.
    /// </summary>
    /// <param name="metadataService">The Phase 6 metadata service.</param>
    /// <param name="logger">The logger.</param>
    public MetadataViewModel(
        IMetadataService metadataService,
        ILogger<MetadataViewModel> logger)
    {
        _metadataService = metadataService ?? throw new ArgumentNullException(nameof(metadataService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _logger.LogInformation("MetadataViewModel initialized with IMetadataService");
    }

    /// <summary>
    /// Initializes the editor session with disc and track data.
    /// </summary>
    /// <param name="disc">The physical disc information.</param>
    /// <param name="currentTracks">The current tracks from the Ripper view.</param>
    public void Initialize(Disc disc, IEnumerable<TrackViewModel> currentTracks)
    {
        _logger.LogInformation("Initializing Metadata Editor...");

        _currentDisc = disc;
        DiscId = _metadataService.CalculateDiscId(disc);

        // Working Copy Strategy: Create new TrackMetadataViewModel instances
        // based on currentTracks (if they have metadata) or create placeholders.
        TrackMetadata.Clear();

        if (currentTracks != null)
        {
            // Use index to ensure track numbers are correct for placeholders if needed
            int index = 1;
            foreach (var track in currentTracks)
            {
                // If source has metadata, use it
                if (track.HasMetadata && track.Metadata != null)
                {
                    TrackMetadata.Add(new TrackMetadataViewModel(track.Metadata));
                }
                else
                {
                    // Create a placeholder entity
                    var entity = new TrackMetadata
                    {
                        TrackNumber = index,
                        Title = $"Track {index:D2}",
                        Artist = "Unknown Artist",
                        Album = "Unknown Album",
                        ArchiveOneId = Guid.NewGuid(),
                        Duration = track.Duration
                    };
                    TrackMetadata.Add(new TrackMetadataViewModel(entity));
                }
                index++;
            }
        }
        else
        {
            _logger.LogWarning("Initialize called with null currentTracks");
        }

        _logger.LogInformation("Initialized with {Count} tracks. DiscID: {Id}", TrackMetadata.Count, DiscId);

        SearchResults.Clear();
        SelectedRelease = null;
        StatusMessage = "Ready to edit";
        IsSearching = false;

        // Initialize Common Album Tags from the first track if available
        if (TrackMetadata.Any())
        {
            var firstTrack = TrackMetadata.First();

            // If the track is a placeholder (Unknown Album), default to empty strings for better UX
            if (firstTrack.Album == "Unknown Album")
            {
                AlbumTitleInput = string.Empty;
                AlbumArtistInput = string.Empty;
                YearInput = string.Empty;
                GenreInput = string.Empty;
            }
            else
            {
                AlbumTitleInput = firstTrack.Album ?? string.Empty;
                AlbumArtistInput = firstTrack.AlbumArtist ?? firstTrack.Artist ?? string.Empty;
                YearInput = firstTrack.Year?.ToString() ?? string.Empty;
                GenreInput = firstTrack.Genre ?? string.Empty;
            }
        }
        else
        {
            AlbumTitleInput = string.Empty;
            AlbumArtistInput = string.Empty;
            YearInput = string.Empty;
            GenreInput = string.Empty;
        }
    }

    /// <summary>
    /// Applies common tags to all tracks.
    /// </summary>
    [RelayCommand]
    private void ApplyCommonTags()
    {
        if (TrackMetadata.Count == 0)
        {
            _logger.LogWarning("No tracks to apply tags to.");
            return;
        }

        _logger.LogInformation("Applying common tags to {Count} tracks", TrackMetadata.Count);

        int? parsedYear = null;
        if (int.TryParse(YearInput, out int yearVal))
        {
            parsedYear = yearVal;
        }

        foreach (var track in TrackMetadata)
        {
            track.Album = AlbumTitleInput;
            track.Artist = AlbumArtistInput;
            track.AlbumArtist = AlbumArtistInput;
            track.Genre = GenreInput;
            track.Year = parsedYear;
        }

        StatusMessage = "Common tags applied to all tracks";
    }

    /// <summary>
    /// Searches MusicBrainz by DiscID and populates search results.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchByDiscIdAsync()
    {
        if (string.IsNullOrWhiteSpace(DiscId))
        {
            StatusMessage = "Please enter a DiscID";
            _logger.LogWarning("Search attempted with empty DiscID");
            return;
        }

        try
        {
            IsSearching = true;
            StatusMessage = "Searching MusicBrainz...";
            
            _logger.LogInformation("Searching for DiscID: {DiscId}", DiscId);

            var result = await _metadataService.SearchByDiscIdAsync(DiscId);

            if (result.IsFailure)
            {
                StatusMessage = $"Search failed: {result.Error!.Value.Message}";
                _logger.LogWarning("Search failed for DiscID {DiscId}: {Error}", 
                    DiscId, result.Error.Value.Message);
                SearchResults.Clear();
                SelectedRelease = null;
                return;
            }

            var releases = result.Value;
            
            SearchResults.Clear();
            foreach (var release in releases)
            {
                SearchResults.Add(new ReleaseViewModel(release));
            }

            if (SearchResults.Any())
            {
                SelectedRelease = SearchResults.First();
                StatusMessage = $"Found {SearchResults.Count} release(s)";
                _logger.LogInformation("Found {Count} releases for DiscID: {DiscId}", 
                    SearchResults.Count, DiscId);

                // Automatically fetch cover art for the first release
                await FetchCoverArtForReleaseAsync(SelectedRelease);
            }
            else
            {
                StatusMessage = "No releases found";
                SelectedRelease = null;
                _logger.LogInformation("No releases found for DiscID: {DiscId}", DiscId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching for DiscID: {DiscId}", DiscId);
            StatusMessage = $"Error: {ex.Message}";
            SearchResults.Clear();
            SelectedRelease = null;
        }
        finally
        {
            IsSearching = false;
        }
    }

    private async Task FetchCoverArtForReleaseAsync(ReleaseViewModel? releaseVm)
    {
        if (releaseVm == null) return;

        try
        {
            IsLoadingCoverArt = true;
            var coverArtResult = await _metadataService.GetCoverArtAsync(releaseVm.ReleaseId);
            if (coverArtResult.IsSuccess)
            {
                await releaseVm.SetCoverArtAsync(coverArtResult.Value);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch cover art for release {Id}", releaseVm.ReleaseId);
        }
        finally
        {
            IsLoadingCoverArt = false;
        }
    }

    /// <summary>
    /// Determines whether the search command can execute.
    /// </summary>
    private bool CanSearch() => !IsSearching && !string.IsNullOrWhiteSpace(DiscId);

    /// <summary>
    /// Generates TrackMetadata from the selected Release.
    /// Uses Phase 6 IMetadataService to create metadata with unique UUIDs.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanGenerateMetadata))]
    private void GenerateMetadata()
    {
        if (SelectedRelease == null)
        {
            StatusMessage = "Please select a release";
            _logger.LogWarning("Generate metadata attempted without selected release");
            return;
        }

        if (_currentDisc == null)
        {
            StatusMessage = "No disc loaded";
            return;
        }

        try
        {
            StatusMessage = "Generating metadata...";
            
            _logger.LogInformation("Generating metadata for release: {ReleaseId} - {Title}", 
                SelectedRelease.ReleaseId, SelectedRelease.Title);

            var tracks = _currentDisc.Value.Tracks.Where(t => t.IsAudioTrack).ToList();

            // Use Phase 6 service to create metadata with UUIDs
            var metadata = _metadataService.CreateTrackMetadata(
                SelectedRelease.Release, 
                tracks);

            // Clear existing and populate with new metadata
            TrackMetadata.Clear();
            foreach (var meta in metadata)
            {
                TrackMetadata.Add(new TrackMetadataViewModel(meta));
            }

            StatusMessage = $"Generated metadata for {TrackMetadata.Count} track(s)";
            _logger.LogInformation("Generated {Count} track metadata with UUIDs", TrackMetadata.Count);

            // Update Common Album Tags inputs from the selected release
            AlbumTitleInput = SelectedRelease.Title ?? string.Empty;
            AlbumArtistInput = SelectedRelease.Artist ?? string.Empty;
            // Assuming the release date format includes year, simplistic parsing
            // ReleaseDate is likely a string like "2000-01-01" or "2000"
            if (!string.IsNullOrEmpty(SelectedRelease.ReleaseDate) && SelectedRelease.ReleaseDate.Length >= 4)
            {
                YearInput = SelectedRelease.ReleaseDate.Substring(0, 4);
            }
            else
            {
                YearInput = string.Empty;
            }
            // Genre is not always available in release info directly, use blank or existing
            GenreInput = string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating metadata for release: {ReleaseId}", 
                SelectedRelease?.ReleaseId);
            StatusMessage = $"Error: {ex.Message}";
        }
    }

    /// <summary>
    /// Determines whether the generate metadata command can execute.
    /// </summary>
    private bool CanGenerateMetadata() => SelectedRelease != null && !IsSearching && _currentDisc != null;

    [RelayCommand]
    private void Confirm()
    {
        // Convert ViewModel back to Entity
        var metadataList = TrackMetadata.Select(vm => vm.ToTrackMetadata()).ToList();

        // Inject Cover Art if available from the selected release
        if (SelectedRelease?.CoverArtBytes != null)
        {
            var coverArt = SelectedRelease.CoverArtBytes;
            _logger.LogInformation("Injecting cover art (Length: {Length}) from selected release", coverArt.Length);

            // Re-assign the list with updated records (TrackMetadata is immutable)
            metadataList = metadataList.Select(m => m with { CoverArt = coverArt }).ToList();
        }
        else
        {
            _logger.LogInformation("No cover art selected to inject");
        }

        if (metadataList.Count > 0)
        {
             _logger.LogInformation("First track metadata cover art length after injection: {Length}",
                 metadataList[0].CoverArt?.Length ?? 0);
        }

        MetadataConfirmed?.Invoke(this, new MetadataConfirmedEventArgs(metadataList));
    }

    [RelayCommand]
    private void Cancel()
    {
        EditCancelled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Notifies that CanSearch state may have changed.
    /// </summary>
    partial void OnDiscIdChanged(string value)
    {
        SearchByDiscIdCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Notifies that command states may have changed.
    /// </summary>
    partial void OnIsSearchingChanged(bool value)
    {
        SearchByDiscIdCommand.NotifyCanExecuteChanged();
        GenerateMetadataCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Notifies that CanGenerateMetadata state may have changed.
    /// </summary>
    partial void OnSelectedReleaseChanged(ReleaseViewModel? value)
    {
        GenerateMetadataCommand.NotifyCanExecuteChanged();
    }
}
