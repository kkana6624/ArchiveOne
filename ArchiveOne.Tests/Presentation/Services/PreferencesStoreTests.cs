using System.Text.Json;
using ArchiveOne.Application.Enums;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Presentation.ViewModels;
using FluentAssertions;
using NSubstitute;

namespace ArchiveOne.Tests.Presentation.Services;

public sealed class PreferencesStoreTests : IDisposable
{
    private readonly TempDirectory _directory = new("PreferencesStoreTests");

    public void Dispose() => _directory.Dispose();

    private static AppPreferences CreatePreferences(string outputDirectory) => new(outputDirectory, 2,
    [
        new EncoderPreference("FLAC", true, 8, false, 0, 320, 2),
        new EncoderPreference("MP3", true, 5, true, 2, 256, 4)
    ]);

    [Fact]
    public async Task SavedPreferencesLoadBackUnchanged()
    {
        // Arrange: the settings folder does not exist yet
        var store = new PreferencesStore(_directory.Combine("ArchiveOne", "settings.json"));
        var preferences = CreatePreferences(@"C:\Music\Archive");

        // Act
        await store.SaveAsync(preferences);
        var loaded = await store.LoadAsync();

        // Assert
        loaded.Should().BeEquivalentTo(preferences);
    }

    [Fact]
    public async Task SavingReplacesThePreviousPreferencesWithoutLeavingTemporaryFiles()
    {
        var path = _directory.Combine("settings.json");
        var store = new PreferencesStore(path);
        await store.SaveAsync(CreatePreferences(@"C:\Old"));

        await store.SaveAsync(CreatePreferences(@"C:\New"));

        (await store.LoadAsync())!.OutputDirectory.Should().Be(@"C:\New");
        Directory.GetFiles(_directory.Path).Should().Equal(path);
    }

    [Fact]
    public async Task PreferencesSavedWithTheRemovedLamePresetOptionStillLoad()
    {
        // Arrange: settings.json written by a version that had the "Use LAME preset" option
        var path = _directory.Combine("settings.json");
        await File.WriteAllTextAsync(path, """
            {
              "OutputDirectory": "C:\\Music\\Archive",
              "ThemeIndex": 1,
              "Encoders": [
                { "Name": "FLAC", "Enabled": true, "FlacLevel": 8, "Verify": false, "Mp3Mode": 0, "Bitrate": 320, "Quality": 2, "UsePreset": true },
                { "Name": "MP3", "Enabled": true, "FlacLevel": 5, "Verify": true, "Mp3Mode": 2, "Bitrate": 256, "Quality": 4, "UsePreset": false }
              ]
            }
            """);
        var settings = new SettingsViewModel(new PreferencesStore(path), Substitute.For<IDriveDetectionService>());

        // Act
        await settings.InitializeAsync();

        // Assert
        settings.StatusMessage.Should().NotBe(UiText.Get("SettingsLoadError"));
        settings.OutputDirectory.Should().Be(@"C:\Music\Archive");
        settings.ThemeIndex.Should().Be(1);
        var flac = settings.EncoderConfigs.Single(e => e.EncoderName == "FLAC");
        flac.IsEnabled.Should().BeTrue();
        flac.FlacCompressionLevel.Should().Be(8);
        flac.FlacVerifyEncoding.Should().BeFalse();
        var mp3 = settings.EncoderConfigs.Single(e => e.EncoderName == "MP3");
        mp3.IsEnabled.Should().BeTrue();
        mp3.Mp3Mode.Should().Be((Mp3EncodingMode)2);
        mp3.Mp3Bitrate.Should().Be(256);
        mp3.Mp3VbrQuality.Should().Be(4);
    }

    [Fact]
    public async Task DriveOffsetsAndTheAccurateRipFlagLoadBackUnchanged()
    {
        var store = new PreferencesStore(_directory.Combine("settings.json"));
        var preferences = CreatePreferences(@"C:\Music\Archive") with
        {
            DriveOffsets = [new DriveOffsetPreference("PLEXTOR DVDR   PX-716A", 30), new DriveOffsetPreference("ASUS DRW-24D5MT", 0)],
            AccurateRipEnabled = true
        };

        await store.SaveAsync(preferences);
        var loaded = await store.LoadAsync();

        loaded.Should().BeEquivalentTo(preferences);
    }

    [Fact]
    public async Task PreferencesSavedBeforeDriveOffsetsExistedStillLoad()
    {
        // Arrange: settings.json written before the DriveOffsets and AccurateRipEnabled keys were added
        var path = _directory.Combine("settings.json");
        await File.WriteAllTextAsync(path, """
            {
              "OutputDirectory": "C:\\Music\\Archive",
              "ThemeIndex": 1,
              "Encoders": [
                { "Name": "FLAC", "Enabled": true, "FlacLevel": 8, "Verify": false, "Mp3Mode": 0, "Bitrate": 320, "Quality": 2 }
              ]
            }
            """);
        var store = new PreferencesStore(path);
        var settings = new SettingsViewModel(store, Substitute.For<IDriveDetectionService>());

        // Act
        var loaded = await store.LoadAsync();
        await settings.InitializeAsync();

        // Assert: no offset is set for any drive, and the AccurateRip server stays off
        loaded!.DriveOffsets.Should().BeNull();
        loaded.AccurateRipEnabled.Should().BeFalse();
        settings.StatusMessage.Should().NotBe(UiText.Get("SettingsLoadError"));
        settings.OutputDirectory.Should().Be(@"C:\Music\Archive");
        settings.AccurateRipEnabled.Should().BeFalse();
        var drive = new CdDriveInfo(@"\\.\E:", "E:") { Model = DriveModel.TryCreate("ASUS", "DRW-24D5MT", "1.00") };
        settings.GetReadOffset(drive).Should().BeNull();
    }

    [Fact]
    public async Task TheAccurateRipFlagIsReadFromTheFileAndWrittenBackUnchanged()
    {
        // The flag has no UI: it is turned on by editing settings.json
        var path = _directory.Combine("settings.json");
        await File.WriteAllTextAsync(path, """
            { "OutputDirectory": "C:\\Music\\Archive", "ThemeIndex": 0, "Encoders": [], "AccurateRipEnabled": true }
            """);
        var store = new PreferencesStore(path);
        var settings = new SettingsViewModel(store, Substitute.For<IDriveDetectionService>());
        await settings.InitializeAsync();

        await settings.SaveCommand.ExecuteAsync(null);

        settings.AccurateRipEnabled.Should().BeTrue();
        (await store.LoadAsync())!.AccurateRipEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task LoadReturnsNull_WhenNothingWasSaved()
    {
        var store = new PreferencesStore(_directory.Combine("settings.json"));

        (await store.LoadAsync()).Should().BeNull();
    }

    [Fact]
    public async Task LoadThrowsJsonException_WhenTheFileIsCorrupt()
    {
        var path = _directory.Combine("settings.json");
        await File.WriteAllTextAsync(path, "{ \"OutputDirectory\": ");
        var store = new PreferencesStore(path);

        var act = () => store.LoadAsync();

        await act.Should().ThrowAsync<JsonException>();
    }

    [Fact]
    public async Task SettingsKeepTheirDefaults_WhenThePreferencesFileIsCorrupt()
    {
        var path = _directory.Combine("settings.json");
        await File.WriteAllTextAsync(path, "not json");
        var settings = new SettingsViewModel(new PreferencesStore(path), Substitute.For<IDriveDetectionService>());
        var defaultDirectory = settings.OutputDirectory;

        await settings.InitializeAsync();

        settings.StatusMessage.Should().Be(UiText.Get("SettingsLoadError"));
        settings.OutputDirectory.Should().Be(defaultDirectory);
        settings.ThemeIndex.Should().Be(0);
    }
}
