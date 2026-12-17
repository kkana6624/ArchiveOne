using System.Text.Json;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Presentation.ViewModels;
using FluentAssertions;

namespace ArchiveOne.Tests.Presentation.Services;

public sealed class PreferencesStoreTests : IDisposable
{
    private readonly TempDirectory _directory = new("PreferencesStoreTests");

    public void Dispose() => _directory.Dispose();

    private static AppPreferences CreatePreferences(string outputDirectory) => new(outputDirectory, 2,
    [
        new EncoderPreference("FLAC", true, 8, false, 0, 320, 2, true),
        new EncoderPreference("MP3", true, 5, true, 2, 256, 4, false)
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
        var settings = new SettingsViewModel(new PreferencesStore(path));
        var defaultDirectory = settings.OutputDirectory;

        await settings.InitializeAsync();

        settings.StatusMessage.Should().Be(UiText.Get("SettingsLoadError"));
        settings.OutputDirectory.Should().Be(defaultDirectory);
        settings.ThemeIndex.Should().Be(0);
    }
}
