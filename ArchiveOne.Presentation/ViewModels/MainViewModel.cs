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

        _logger.LogInformation("MainViewModel initialized with injected child ViewModels");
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
