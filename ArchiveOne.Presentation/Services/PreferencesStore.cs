using System.Text.Json;

namespace ArchiveOne.Presentation.Services;

public sealed record EncoderPreference(string Name, bool Enabled, int FlacLevel, bool Verify,
    int Mp3Mode, int Bitrate, int Quality, bool UsePreset);
public sealed record AppPreferences(string OutputDirectory, int ThemeIndex, IReadOnlyList<EncoderPreference> Encoders);

public interface IPreferencesStore
{
    Task<AppPreferences?> LoadAsync();
    Task SaveAsync(AppPreferences preferences);
}

public sealed class PreferencesStore(string? path = null) : IPreferencesStore
{
    private readonly string _path = path ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArchiveOne", "settings.json");

    public async Task<AppPreferences?> LoadAsync()
    {
        if (!File.Exists(_path)) return null;
        await using var stream = File.OpenRead(_path);
        return await JsonSerializer.DeserializeAsync<AppPreferences>(stream);
    }

    public async Task SaveAsync(AppPreferences preferences)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporaryPath = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = File.Create(temporaryPath))
                await JsonSerializer.SerializeAsync(stream, preferences, new JsonSerializerOptions { WriteIndented = true });
            File.Move(temporaryPath, _path, overwrite: true);
        }
        finally { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
    }
}
