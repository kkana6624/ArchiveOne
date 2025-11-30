using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using ArchiveOne.Presentation.ViewModels;
using System.Diagnostics;

namespace ArchiveOne.Presentation;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : Microsoft.UI.Xaml.Application
{
    private IServiceProvider? _serviceProvider;

    /// <summary>
    /// Initializes the singleton application object.  This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        InitializeComponent();
        UnhandledException += App_UnhandledException;
    }

    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        Debug.WriteLine($"Unhandled exception: {e.Exception}");
        e.Handled = true;
    }

    /// <summary>
    /// Invoked when the application is launched.
    /// </summary>
    /// <param name="args">Details about the launch request and process.</param>
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // DI Container setup
        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        // Main Window
        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        
        // アプリケーション終了時のクリーンアップ
        mainWindow.Closed += (s, e) =>
        {
            Debug.WriteLine("[App] Main window closed - disposing ServiceProvider");
            
            if (_serviceProvider is IDisposable disposable)
            {
                disposable.Dispose();
                Debug.WriteLine("[App] ServiceProvider disposed");
            }
            
            _serviceProvider = null;
        };
        
        mainWindow.Activate();
    }

    /// <summary>
    /// Configures dependency injection services.
    /// </summary>
    private void ConfigureServices(IServiceCollection services)
    {
        // Logging
        services.AddLogging(builder =>
        {
            builder.AddDebug();
            builder.SetMinimumLevel(LogLevel.Information);
        });

        // Infrastructure Services
        services.AddSingleton<ArchiveOne.Application.Interfaces.IDriveDetectionService, 
            ArchiveOne.Infrastructure.Hardware.WindowsDriveDetectionService>();

        // Note: ICdDrive is not registered here because it requires a specific drive path.
        // ViewModels will create instances as needed.

        // Encoders
        services.AddTransient<ArchiveOne.Application.Interfaces.IEncoder, 
            ArchiveOne.Infrastructure.Encoders.WavEncoder>();

        // Phase 6: Metadata Services
        services.AddScoped<ArchiveOne.Application.Services.IMetadataService, 
            ArchiveOne.Application.Services.MetadataService>();
        services.AddScoped<ArchiveOne.Application.Interfaces.IMusicBrainzClient, 
            ArchiveOne.Infrastructure.Metadata.MusicBrainzClient>();
        services.AddScoped<ArchiveOne.Application.Interfaces.ITagWriter, 
            ArchiveOne.Infrastructure.Metadata.TagLibWriter>();

        // HttpClient for MusicBrainzClient
        services.AddHttpClient();

        // ViewModels
        services.AddTransient<MainViewModel>();

        // Views
        services.AddTransient<MainWindow>();
    }
}
