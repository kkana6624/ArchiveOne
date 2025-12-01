using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.DTOs;

namespace ArchiveOne.Presentation.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly ILogger<SettingsViewModel> _logger;

    [ObservableProperty]
    private string _defaultOutputDirectory;

    [ObservableProperty]
    private string _theme;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public SettingsViewModel(
        ISettingsService settingsService,
        ILogger<SettingsViewModel> logger)
    {
        _settingsService = settingsService;
        _logger = logger;

        // Initialize from current settings
        // Note: In a real app we might want to defer this or handle it asynchronously if it wasn't pre-loaded
        var current = _settingsService.CurrentSettings;
        _defaultOutputDirectory = current.DefaultOutputDirectory;
        _theme = current.Theme;
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        try
        {
            StatusMessage = "Saving...";

            var newSettings = new AppSettings
            {
                DefaultOutputDirectory = DefaultOutputDirectory,
                Theme = Theme,
                // Preserve existing encoder settings for now, or we could bind them here too
                EncoderSettings = _settingsService.CurrentSettings.EncoderSettings
            };

            await _settingsService.SaveAsync(newSettings);

            StatusMessage = "Settings saved.";
            _logger.LogInformation("Settings saved successfully");
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error saving: {ex.Message}";
            _logger.LogError(ex, "Failed to save settings");
        }
    }
}
