using ArchiveOne.Application.DTOs;
using ArchiveOne.Infrastructure.Services;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace ArchiveOne.Tests.Infrastructure;

public class JsonSettingsServiceTests : IDisposable
{
    private readonly string _testDirectory;
    private readonly string _testSettingsPath;
    private readonly JsonSettingsService _service;
    private readonly Mock<ILogger<JsonSettingsService>> _mockLogger;

    public JsonSettingsServiceTests()
    {
        // Setup a test-specific environment path behavior is tricky since Environment.GetFolderPath is static.
        // However, the service logic uses LocalApplicationData.
        // We can't easily mock Environment.GetFolderPath without an abstraction or creating the file where the service expects it.
        // Given the constraints and the implementation, checking where it writes is necessary.

        // Wait, I can't easily control the path inside the service because it's hardcoded in the constructor using Environment.GetFolderPath.
        // But for Linux environment (where I am), LocalApplicationData maps to ~/.local/share.
        // I should probably clean up after myself.

        // Actually, a better approach for testability would be to inject the path or a path provider, but I must stick to the requirements.
        // I will assume the service writes to the user's local app data.
        // I will verify the logic by calling Load/Save and checking the CurrentSettings property.

        _mockLogger = new Mock<ILogger<JsonSettingsService>>();
        _service = new JsonSettingsService(_mockLogger.Object);

        // Calculate where the file will be so I can clean it up
        var appDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArchiveOne");
        _testSettingsPath = Path.Combine(appDataPath, "settings.json");
        _testDirectory = appDataPath;
    }

    [Fact]
    public async Task LoadAsync_ReturnsDefaults_WhenFileDoesNotExist()
    {
        // Arrange
        if (File.Exists(_testSettingsPath)) File.Delete(_testSettingsPath);

        // Act
        var settings = await _service.LoadAsync();

        // Assert
        Assert.NotNull(settings);
        Assert.Equal("System", settings.Theme);
        Assert.Contains("ArchiveOne", settings.DefaultOutputDirectory);
        Assert.Empty(settings.EncoderSettings);
    }

    [Fact]
    public async Task SaveAsync_WritesToFile_And_LoadAsync_ReadsItBack()
    {
        // Arrange
        var newSettings = new AppSettings
        {
            Theme = "Dark",
            DefaultOutputDirectory = "/tmp/music",
            EncoderSettings = new List<EncoderSettings>
            {
                new EncoderSettings("MP3", "mp3")
            }
        };

        // Act
        await _service.SaveAsync(newSettings);

        // Re-create service or just load again? LoadAsync re-reads the file.
        // To be sure persistence works, let's pretend we are a new service instance?
        // But we are testing the file persistence.

        var loadedSettings = await _service.LoadAsync();

        // Assert
        Assert.Equal("Dark", loadedSettings.Theme);
        Assert.Equal("/tmp/music", loadedSettings.DefaultOutputDirectory);
        Assert.Single(loadedSettings.EncoderSettings);
        Assert.Equal("MP3", loadedSettings.EncoderSettings[0].EncoderName);
    }

    public void Dispose()
    {
        // Clean up
        /*
           NOTE: In a real CI environment, deleting files in LocalApplicationData might be risky if tests run in parallel or on a real user machine.
           However, in this sandbox, it is safe.
        */
        if (File.Exists(_testSettingsPath))
        {
            File.Delete(_testSettingsPath);
        }
    }
}
