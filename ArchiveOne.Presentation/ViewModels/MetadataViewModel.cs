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
    // TODO: Step 7.3-3 - Uncomment after ReleaseViewModel is created
    // [ObservableProperty]
    // private ObservableCollection<ReleaseViewModel> _searchResults = new();

    // [ObservableProperty]
    // private ReleaseViewModel? _selectedRelease;

    // Generated metadata
    // TODO: Step 7.3-4 - Uncomment after TrackMetadataViewModel is created
    // [ObservableProperty]
    // private ObservableCollection<TrackMetadataViewModel> _trackMetadata = new();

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
}
