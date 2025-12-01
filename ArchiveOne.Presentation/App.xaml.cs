using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using ArchiveOne.Presentation.ViewModels;
using System.Diagnostics;
using ArchiveOne.Application;
using ArchiveOne.Infrastructure;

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
    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        // DI Container setup
        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        // Load settings before showing UI
        var settingsService = _serviceProvider.GetRequiredService<ArchiveOne.Application.Interfaces.ISettingsService>();
        await settingsService.LoadAsync();

        // Main Window
        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        
        // \x83A\x83v\x83\x8a\x83P\x81[\x83V\x83\x87\x83\x93\x8fI\x97\xb9\x8e\x9e\x82̃N\x83\x8a\x81[\x83\x93\x83A\x83b\x83v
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

        // Application Layer Services
        services.AddApplication();

        // Infrastructure Layer Services
        services.AddInfrastructure();

        // ViewModels
        services.AddTransient<MainViewModel>();
        services.AddTransient<CdRipperViewModel>();
        services.AddTransient<MetadataViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Views
        services.AddTransient<MainWindow>();
    }
}
