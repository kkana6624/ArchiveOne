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

        try
        {
            StatusMessage = "Generating metadata...";
            
            _logger.LogInformation("Generating metadata for release: {ReleaseId} - {Title}", 
                SelectedRelease.ReleaseId, SelectedRelease.Title);

            // Create dummy tracks based on recording count
            // In a real scenario, this would come from the loaded disc
            var tracks = CreateDummyTracks(SelectedRelease.TrackCount);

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
    private bool CanGenerateMetadata() => SelectedRelease != null && !IsSearching;

    /// <summary>
    /// Creates dummy Track entities for testing.
    /// In production, these would come from the actual CD disc.
    /// </summary>
    /// <param name="count">Number of tracks to create.</param>
    /// <returns>A read-only list of dummy tracks.</returns>
    private IReadOnlyList<Track> CreateDummyTracks(int count)
    {
        var tracks = new List<Track>();
        for (int i = 0; i < count; i++)
        {
            tracks.Add(new Track
            {
                Number = i + 1,
                StartFrame = i * 7500,      // Dummy frame positions
                EndFrame = (i + 1) * 7500,  // (~3 minutes per track in CD frames)
                Type = TrackType.Audio
            });
        }
        return tracks.AsReadOnly();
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
