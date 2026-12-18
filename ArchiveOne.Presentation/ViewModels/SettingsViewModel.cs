using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Application.Enums;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Presentation.ViewModels;

public partial class SettingsViewModel(IPreferencesStore store, IDriveDetectionService drives) : ObservableObject
{
    /// <summary>The AccurateRip drive offset list the user is directed to (ADR 003, decision 3).</summary>
    public static Uri DriveOffsetsListUri { get; } = new("https://www.accuraterip.com/driveoffsets.htm");

    /// <summary>Manually entered read offsets by <see cref="DriveModel.Key"/>, including drives not connected now.</summary>
    private readonly Dictionary<string, int> _readOffsets = new(StringComparer.Ordinal);
    private bool _showingReadOffset;

    [ObservableProperty] public partial string OutputDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "ArchiveOne");
    [ObservableProperty] public partial int ThemeIndex { get; set; }
    [ObservableProperty] public partial string StatusMessage { get; set; } = UiText.Get("SettingsHint");
    [ObservableProperty] public partial bool IsLocked { get; set; }
    [ObservableProperty] public partial CdDriveInfo? SelectedOffsetDrive { get; set; }
    /// <summary>The number box value for the selected drive; NaN when the offset is not set.</summary>
    [ObservableProperty] public partial double ReadOffsetInput { get; set; } = double.NaN;
    [ObservableProperty] public partial string ReadOffsetError { get; set; } = string.Empty;
    public bool CanEdit => !IsLocked;
    public ObservableCollection<EncoderConfigViewModel> EncoderConfigs { get; } =
        [EncoderConfigViewModel.CreateWavConfig(), EncoderConfigViewModel.CreateFlacConfig(), EncoderConfigViewModel.CreateMp3Config()];
    /// <summary>The detected drives offered in the drive offset section.</summary>
    public ObservableCollection<CdDriveInfo> OffsetDrives { get; } = [];
    public bool CanEditReadOffset => CanEdit && SelectedOffsetDrive?.Model is not null;
    public bool HasReadOffsetError => ReadOffsetError.Length > 0;
    public string ReadOffsetState => SelectedOffsetDrive switch
    {
        null => UiText.Get("ReadOffsetNoDrive"),
        { Model: null } => UiText.Get("ReadOffsetNoModel"),
        _ => GetReadOffset(SelectedOffsetDrive) is { } samples
            ? UiText.Get("ReadOffsetSet", samples.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture))
            : UiText.Get("ReadOffsetNotSet")
    };

    /// <summary>
    /// Whether the AccurateRip server may be queried. It has no UI: it is read from settings.json
    /// and written back unchanged (ADR 003, decision 1).
    /// </summary>
    public bool AccurateRipEnabled { get; private set; }

    /// <summary>
    /// Returns the read offset entered for the drive's model, or <c>null</c> when it is not set or
    /// the drive's model is unknown. Like the other settings, this is the current value, saved or not.
    /// </summary>
    public int? GetReadOffset(CdDriveInfo drive) =>
        drive.Model is { } model && _readOffsets.TryGetValue(model.Key, out var samples) ? samples : null;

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
            }
            _readOffsets.Clear();
            // An entry out of range is dropped (the drive becomes "not set") rather than clamped to a wrong offset.
            foreach (var item in saved.DriveOffsets ?? [])
                if (!string.IsNullOrWhiteSpace(item?.DriveModel) && ReadOffset.Create(item.ReadOffsetSamples).IsSuccess)
                    _readOffsets[item.DriveModel] = item.ReadOffsetSamples;
            AccurateRipEnabled = saved.AccurateRipEnabled;
            ShowSelectedReadOffset();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        { StatusMessage = UiText.Get("SettingsLoadError"); }
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(OutputDirectory) || !Path.IsPathFullyQualified(OutputDirectory))
        { StatusMessage = UiText.Get("OutputPathError"); return; }
        if (HasReadOffsetError) { StatusMessage = ReadOffsetError; return; }
        try
        {
            await store.SaveAsync(new AppPreferences(OutputDirectory, ThemeIndex,
                EncoderConfigs.Select(e => new EncoderPreference(e.EncoderName, e.IsEnabled, e.FlacCompressionLevel,
                    e.FlacVerifyEncoding, (int)e.Mp3Mode, e.Mp3Bitrate, e.Mp3VbrQuality)).ToArray(),
                _readOffsets.OrderBy(o => o.Key, StringComparer.Ordinal)
                    .Select(o => new DriveOffsetPreference(o.Key, o.Value)).ToArray(),
                AccurateRipEnabled));
            StatusMessage = UiText.Get("SettingsSaved");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { StatusMessage = UiText.Get("SettingsSaveError", ex.Message); }
    }

    /// <summary>Lists the connected drives for the drive offset section, keeping the selected drive when it is still there.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task DetectDrivesAsync()
    {
        var selected = SelectedOffsetDrive?.DevicePath;
        Result<IReadOnlyList<CdDriveInfo>> result;
        try { result = await drives.GetAvailableDrivesAsync(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { result = Result<IReadOnlyList<CdDriveInfo>>.Failure(new(ErrorCodes.UnknownError, ex.Message)); }
        OffsetDrives.Clear();
        if (result.IsSuccess) foreach (var drive in result.Value) OffsetDrives.Add(drive);
        SelectedOffsetDrive = OffsetDrives.FirstOrDefault(d => d.DevicePath == selected) ?? OffsetDrives.FirstOrDefault();
        if (result.IsFailure)
            StatusMessage = result.Error!.Value.Code == ErrorCodes.NoDrive
                ? UiText.Get("NoDrives") : UiText.Get("ReadOffsetDetectError", result.Error.Value.Message);
    }

    /// <summary>Returns the selected drive's offset to "not set".</summary>
    [RelayCommand(CanExecute = nameof(CanEditReadOffset))]
    private void ClearReadOffset() => ReadOffsetInput = double.NaN;

    partial void OnSelectedOffsetDriveChanged(CdDriveInfo? value) => ShowSelectedReadOffset();

    partial void OnReadOffsetInputChanged(double value)
    {
        if (_showingReadOffset || SelectedOffsetDrive?.Model is not { } model) return;
        if (double.IsNaN(value)) { _readOffsets.Remove(model.Key); ReadOffsetError = string.Empty; }
        else if (value != Math.Floor(value) || value is < int.MinValue or > int.MaxValue
            || ReadOffset.Create((int)value).IsFailure)
            // The previous offset stays in effect until the input is corrected; saving is refused meanwhile.
            ReadOffsetError = UiText.Get("ReadOffsetRangeError", ReadOffset.MinSamples, ReadOffset.MaxSamples);
        else { _readOffsets[model.Key] = (int)value; ReadOffsetError = string.Empty; }
        OnPropertyChanged(nameof(ReadOffsetState));
    }

    partial void OnReadOffsetErrorChanged(string value) => OnPropertyChanged(nameof(HasReadOffsetError));

    private void ShowSelectedReadOffset()
    {
        _showingReadOffset = true;
        try
        {
            ReadOffsetInput = SelectedOffsetDrive is { } drive && GetReadOffset(drive) is { } samples ? samples : double.NaN;
            ReadOffsetError = string.Empty;
        }
        finally { _showingReadOffset = false; }
        OnPropertyChanged(nameof(ReadOffsetState)); OnPropertyChanged(nameof(CanEditReadOffset));
        ClearReadOffsetCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsLockedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanEdit)); OnPropertyChanged(nameof(CanEditReadOffset));
        SaveCommand.NotifyCanExecuteChanged(); DetectDrivesCommand.NotifyCanExecuteChanged();
        ClearReadOffsetCommand.NotifyCanExecuteChanged();
    }
}
