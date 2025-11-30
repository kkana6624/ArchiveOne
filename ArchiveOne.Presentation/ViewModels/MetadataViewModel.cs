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
    /// <returns>True if search can execute; otherwise, false.</returns>
    private bool CanSearch() => !IsSearching && !string.IsNullOrWhiteSpace(DiscId);

    /// <summary>
    /// Notifies that CanSearch state may have changed.
    /// </summary>
    partial void OnDiscIdChanged(string value)
    {
        SearchByDiscIdCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Notifies that CanSearch state may have changed.
    /// </summary>
    partial void OnIsSearchingChanged(bool value)
    {
        SearchByDiscIdCommand.NotifyCanExecuteChanged();
    }
}
