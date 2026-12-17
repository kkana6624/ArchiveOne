using ArchiveOne.Application.Enums;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Presentation.ViewModels;
using FluentAssertions;
using NSubstitute;

namespace ArchiveOne.Tests.Presentation.ViewModels;

public sealed class SettingsViewModelTests
{
    private readonly IPreferencesStore _store = Substitute.For<IPreferencesStore>();
    private readonly SettingsViewModel _settings;

    public SettingsViewModelTests()
    {
        _settings = new SettingsViewModel(_store) { OutputDirectory = Path.GetTempPath() };
    }

    /// <summary>Saves the current settings and loads them into a fresh view model.</summary>
    private async Task<SettingsViewModel> SaveAndRestoreAsync()
    {
        await _settings.SaveCommand.ExecuteAsync(null);
        var saved = (AppPreferences)_store.ReceivedCalls().Single(c => c.GetMethodInfo().Name == "SaveAsync").GetArguments()[0]!;
        var store = Substitute.For<IPreferencesStore>();
        store.LoadAsync().Returns(saved);
        var restored = new SettingsViewModel(store);
        await restored.InitializeAsync();
        return restored;
    }

    [Fact]
    public async Task SavedPreferencesRestoreTheThemePathAndEncoderSettings()
    {
        _settings.ThemeIndex = 2;
        var flac = _settings.EncoderConfigs.Single(e => e.EncoderName == "FLAC");
        flac.FlacCompressionLevel = 8;

        var restored = await SaveAndRestoreAsync();

        restored.OutputDirectory.Should().Be(_settings.OutputDirectory);
        restored.ThemeIndex.Should().Be(2);
        restored.EncoderConfigs.Single(e => e.EncoderName == "FLAC").FlacCompressionLevel.Should().Be(8);
    }

    [Theory]
    [InlineData(Mp3EncodingMode.CBR, 192, 2, false)]
    [InlineData(Mp3EncodingMode.ABR, 256, 2, true)]
    [InlineData(Mp3EncodingMode.VBR, 128, 5, false)]
    public async Task SavedMp3SettingsSurviveARoundTrip(Mp3EncodingMode mode, int bitrate, int vbrQuality, bool usePreset)
    {
        // Arrange: the mode is set first, as the UI does; its defaults are then overridden
        var mp3 = _settings.EncoderConfigs.Single(e => e.EncoderName == "MP3");
        mp3.IsEnabled = true;
        mp3.Mp3Mode = mode;
        mp3.Mp3Bitrate = bitrate;
        mp3.Mp3VbrQuality = vbrQuality;
        mp3.Mp3UsePreset = usePreset;

        // Act
        var restored = (await SaveAndRestoreAsync()).EncoderConfigs.Single(e => e.EncoderName == "MP3");

        // Assert: loading the mode must not overwrite the saved bitrate or quality with its defaults
        restored.IsEnabled.Should().BeTrue();
        restored.Mp3Mode.Should().Be(mode);
        restored.Mp3Bitrate.Should().Be(bitrate);
        restored.Mp3VbrQuality.Should().Be(vbrQuality);
        restored.Mp3UsePreset.Should().Be(usePreset);
    }

    [Fact]
    public async Task SaveRejectsARelativeOutputDirectory()
    {
        _settings.OutputDirectory = "relative\\path";

        await _settings.SaveCommand.ExecuteAsync(null);

        await _store.DidNotReceive().SaveAsync(Arg.Any<AppPreferences>());
        _settings.StatusMessage.Should().Be(UiText.Get("OutputPathError"));
    }

    [Fact]
    public void LockedSettingsCannotBeSaved()
    {
        _settings.IsLocked = true;

        _settings.CanEdit.Should().BeFalse();
        _settings.SaveCommand.CanExecute(null).Should().BeFalse();
        _settings.IsLocked = false;
        _settings.SaveCommand.CanExecute(null).Should().BeTrue();
    }
}
