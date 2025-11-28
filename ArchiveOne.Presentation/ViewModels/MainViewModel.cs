using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Presentation.ViewModels;

/// <summary>
/// Main view model for the application.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly ArchiveOne.Application.Interfaces.IDriveDetectionService _driveDetectionService;
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private bool _isLoading;

    /// <summary>
    /// Initializes a new instance of the MainViewModel class.
    /// </summary>
    public MainViewModel(
        ArchiveOne.Application.Interfaces.IDriveDetectionService driveDetectionService,
        ILogger<MainViewModel> logger)
    {
        _driveDetectionService = driveDetectionService;
        _logger = logger;
    }

    [RelayCommand]
    private async Task LoadDrivesAsync()
    {
        try
        {
            IsLoading = true;
            StatusMessage = "Loading drives...";
            
            _logger.LogInformation("Loading available CD drives");
            
            var drives = _driveDetectionService.GetAvailableDrives();
            
            _logger.LogInformation("Found {Count} drives", drives.Count);
            StatusMessage = $"Found {drives.Count} CD drive(s)";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load drives");
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
}
