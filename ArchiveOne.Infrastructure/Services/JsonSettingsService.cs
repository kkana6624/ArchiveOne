using System.Text.Json;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Services;

public class JsonSettingsService : ISettingsService
{
    private readonly string _settingsFilePath;
    private readonly ILogger<JsonSettingsService> _logger;
    private AppSettings _currentSettings;

    public AppSettings CurrentSettings => _currentSettings;

    public JsonSettingsService(ILogger<JsonSettingsService> logger)
    {
        _logger = logger;

        var appDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArchiveOne");
        _settingsFilePath = Path.Combine(appDataPath, "settings.json");

        // Initialize with default settings until loaded
        _currentSettings = new AppSettings();
    }

    public async Task<AppSettings> LoadAsync()
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                _logger.LogInformation("Settings file not found at {Path}. Using defaults.", _settingsFilePath);
                _currentSettings = new AppSettings();
                return _currentSettings;
            }

            using var stream = File.OpenRead(_settingsFilePath);
            var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream);

            if (settings == null)
            {
                _logger.LogWarning("Failed to deserialize settings. Using defaults.");
                _currentSettings = new AppSettings();
            }
            else
            {
                _currentSettings = settings;
                _logger.LogInformation("Settings loaded successfully from {Path}", _settingsFilePath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading settings from {Path}. Using defaults.", _settingsFilePath);
            _currentSettings = new AppSettings();
        }

        return _currentSettings;
    }

    public async Task SaveAsync(AppSettings settings)
    {
        try
        {
            var directory = Path.GetDirectoryName(_settingsFilePath);
            if (directory != null && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var stream = File.Create(_settingsFilePath);
            var options = new JsonSerializerOptions { WriteIndented = true };
            await JsonSerializer.SerializeAsync(stream, settings, options);

            _currentSettings = settings;
            _logger.LogInformation("Settings saved to {Path}", _settingsFilePath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving settings to {Path}", _settingsFilePath);
            throw; // Re-throw to let the caller know save failed
        }
    }
}
