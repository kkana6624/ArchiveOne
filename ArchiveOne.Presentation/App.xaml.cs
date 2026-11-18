using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Application.Services;
using ArchiveOne.Application.UseCases;
using ArchiveOne.Infrastructure.Factories;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Infrastructure.Metadata;
using ArchiveOne.Infrastructure.Services;
using ArchiveOne.Presentation.Services;
using ArchiveOne.Presentation.ViewModels;

namespace ArchiveOne.Presentation;

public partial class App : Microsoft.UI.Xaml.Application
{
    private ServiceProvider? _services;
    private MainWindow? _window;
    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddDebug().SetMinimumLevel(LogLevel.Information));
        services.AddSingleton<IDriveDetectionService, WindowsDriveDetectionService>();
        services.AddSingleton<ICdDriveFactory, CdDriveFactory>();
        services.AddSingleton<IEncoderFactory, EncoderFactory>();
        services.AddSingleton<IFileStorageService, LocalFileStorageService>();
        services.AddSingleton<IRipDiscUseCase, RipDiscUseCase>();
        services.AddSingleton<IMetadataService, MetadataService>();
        services.AddSingleton<ITagWriter, TagLibWriter>();
        services.AddHttpClient("MusicBrainz", client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ArchiveOne/0.7.0 ( https://github.com/kkana6624/ArchiveOne )");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddSingleton<IMusicBrainzClient>(sp => new MusicBrainzClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient("MusicBrainz"),
            sp.GetRequiredService<ILogger<MusicBrainzClient>>()));
        services.AddSingleton<IPreferencesStore, PreferencesStore>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<CdRipperViewModel>();
        services.AddSingleton<MetadataViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
#if DEBUG
        Diagnostics.UiTestServices.Configure(services, Environment.GetCommandLineArgs());
#endif
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        await _services.GetRequiredService<SettingsViewModel>().InitializeAsync();
        _window = _services.GetRequiredService<MainWindow>();
        _window.Closed += (_, _) => { _services?.Dispose(); _services = null; _window = null; };
        _window.Activate();
    }
}
