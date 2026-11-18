using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Application.Enums;

namespace ArchiveOne.Presentation.ViewModels;

public partial class SettingsViewModel(IPreferencesStore store) : ObservableObject
{
    [ObservableProperty] public partial string OutputDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "ArchiveOne");
    [ObservableProperty] public partial int ThemeIndex { get; set; }
    [ObservableProperty] public partial string StatusMessage { get; set; } = UiText.Get("SettingsHint");
    [ObservableProperty] public partial bool IsLocked { get; set; }
    public bool CanEdit => !IsLocked;
    public ObservableCollection<EncoderConfigViewModel> EncoderConfigs { get; } =
        [EncoderConfigViewModel.CreateWavConfig(), EncoderConfigViewModel.CreateFlacConfig(), EncoderConfigViewModel.CreateMp3Config()];

    public async Task InitializeAsync()
    {
        try
        {
            var saved = await store.LoadAsync();
            if (saved is null) return;
            if (Path.IsPathFullyQualified(saved.OutputDirectory)) OutputDirectory = saved.OutputDirectory;
            ThemeIndex = Math.Clamp(saved.ThemeIndex, 0, 2);
            foreach (var item in saved.Encoders ?? [])
            {
                var encoder = EncoderConfigs.FirstOrDefault(e => e.EncoderName == item.Name);
                if (encoder is null) continue;
                encoder.IsEnabled = item.Enabled;
                encoder.FlacCompressionLevel = Math.Clamp(item.FlacLevel, 0, 8);
                encoder.FlacVerifyEncoding = item.Verify;
                encoder.Mp3Mode = Enum.IsDefined(typeof(Mp3EncodingMode), item.Mp3Mode) ? (Mp3EncodingMode)item.Mp3Mode : Mp3EncodingMode.CBR;
                encoder.Mp3Bitrate = Math.Clamp(item.Bitrate, 32, 320);
                encoder.Mp3VbrQuality = Math.Clamp(item.Quality, 0, 9);
                encoder.Mp3UsePreset = item.UsePreset;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        { StatusMessage = UiText.Get("SettingsLoadError"); }
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(OutputDirectory) || !Path.IsPathFullyQualified(OutputDirectory))
        { StatusMessage = UiText.Get("OutputPathError"); return; }
        try
        {
            await store.SaveAsync(new AppPreferences(OutputDirectory, ThemeIndex,
                EncoderConfigs.Select(e => new EncoderPreference(e.EncoderName, e.IsEnabled, e.FlacCompressionLevel,
                    e.FlacVerifyEncoding, (int)e.Mp3Mode, e.Mp3Bitrate, e.Mp3VbrQuality, e.Mp3UsePreset)).ToArray()));
            StatusMessage = UiText.Get("SettingsSaved");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { StatusMessage = UiText.Get("SettingsSaveError", ex.Message); }
    }

    partial void OnIsLockedChanged(bool value)
    { OnPropertyChanged(nameof(CanEdit)); SaveCommand.NotifyCanExecuteChanged(); }
}
