using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// Main view model for the application.
/// Acts as a shell for child ViewModels.
/// </summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ILogger<MainViewModel> _logger;

    // Child ViewModels injected via DI
    public CdRipperViewModel CdRipperVM { get; }
    public MetadataViewModel MetadataVM { get; }
    public SettingsViewModel SettingsVM { get; }

    [ObservableProperty]
    private int _selectedViewIndex;

    private bool _isDisposed;

    /// <summary>
    /// Initializes a new instance of the MainViewModel class.
    /// </summary>
    public MainViewModel(
        CdRipperViewModel cdRipperVM,
        MetadataViewModel metadataVM,
        SettingsViewModel settingsVM,
        ILogger<MainViewModel> logger)
    {
        CdRipperVM = cdRipperVM;
        MetadataVM = metadataVM;
        SettingsVM = settingsVM;
        _logger = logger;

        // Wire up events for coordination
        CdRipperVM.MetadataEditRequested += OnMetadataEditRequested;
        CdRipperVM.DiscLoaded += OnDiscLoaded;
        MetadataVM.MetadataConfirmed += OnMetadataConfirmed;
        MetadataVM.EditCancelled += OnEditCancelled;

        _logger.LogInformation("MainViewModel initialized with injected child ViewModels");
    }

    private void OnDiscLoaded(object? sender, Domain.Entities.Disc disc)
    {
        _logger.LogInformation("Disc loaded, initializing Metadata view in background");
        MetadataVM.Initialize(disc, CdRipperVM.Tracks);
    }

    private void OnMetadataEditRequested(object? sender, Domain.Entities.Disc disc)
    {
        _logger.LogInformation("Switching to Metadata view for editing");
        MetadataVM.Initialize(disc, CdRipperVM.Tracks);
        SelectedViewIndex = 1; // Switch to Metadata view
    }

    private void OnMetadataConfirmed(object? sender, MetadataConfirmedEventArgs e)
    {
        _logger.LogInformation("Metadata confirmed, applying changes and switching back to Ripper");
        CdRipperVM.ApplyMetadataChanges(e.Metadata);
        SelectedViewIndex = 0; // Switch back to Ripper
    }

    private void OnEditCancelled(object? sender, EventArgs e)
    {
        _logger.LogInformation("Metadata edit cancelled, switching back to Ripper");
        SelectedViewIndex = 0; // Switch back to Ripper
    }

    /// <summary>
    /// Releases all resources used by the MainViewModel.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
            return;

        _logger.LogInformation("Disposing MainViewModel");
        System.Diagnostics.Debug.WriteLine("[MainViewModel] Dispose called");

        // Unsubscribe from events
        if (CdRipperVM != null)
        {
            CdRipperVM.MetadataEditRequested -= OnMetadataEditRequested;
            CdRipperVM.DiscLoaded -= OnDiscLoaded;
        }
        if (MetadataVM != null)
        {
            MetadataVM.MetadataConfirmed -= OnMetadataConfirmed;
            MetadataVM.EditCancelled -= OnEditCancelled;
        }

        // Dispose child view models if they implement IDisposable
        // Note: Since they are injected as Transient, we are responsible for them if we own the scope,
        // but typically the DI container handles disposal if they were created within a scope.
        // However, MainViewModel is Transient too, and its lifetime is tied to the Window.
        // We will manually dispose them here to be safe, assuming MainViewModel effectively owns them for the session.
        if (CdRipperVM is IDisposable ripperDisposable)
            ripperDisposable.Dispose();

        if (MetadataVM is IDisposable metadataDisposable)
            metadataDisposable.Dispose();

        if (SettingsVM is IDisposable settingsDisposable)
            settingsDisposable.Dispose();

        _isDisposed = true;
        System.Diagnostics.Debug.WriteLine("[MainViewModel] Dispose completed");

        // Suppress finalization since Dispose has been called
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Finalizer to detect resource leaks.
    /// </summary>
    ~MainViewModel()
    {
        System.Diagnostics.Debug.WriteLine("[MainViewModel] Finalizer called - potential resource leak detected!");
        _logger.LogWarning("MainViewModel finalizer called - Dispose was not called properly");
    }
}
