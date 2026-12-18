using System.Text.Json;

namespace ArchiveOne.Presentation.Services;

public sealed record EncoderPreference(string Name, bool Enabled, int FlacLevel, bool Verify,
    int Mp3Mode, int Bitrate, int Quality);
/// <summary>A manually entered read offset (AccurateRip / EAC sign), keyed by <c>DriveModel.Key</c>.</summary>
public sealed record DriveOffsetPreference(string DriveModel, int ReadOffsetSamples);
/// <param name="DriveOffsets">Read offsets per drive model; a model without an entry is "not set". Absent (null) in older files.</param>
/// <param name="AccurateRipEnabled">Whether the AccurateRip server may be queried. Off by default and settable only
/// in settings.json until Illustrate grants access (ADR 003, decision 1).</param>
public sealed record AppPreferences(string OutputDirectory, int ThemeIndex, IReadOnlyList<EncoderPreference> Encoders,
    IReadOnlyList<DriveOffsetPreference>? DriveOffsets = null, bool AccurateRipEnabled = false);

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
