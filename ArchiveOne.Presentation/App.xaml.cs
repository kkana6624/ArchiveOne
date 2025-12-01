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

        services.AddSingleton<ArchiveOne.Application.Interfaces.ICdDriveFactory,
            ArchiveOne.Infrastructure.Factories.CdDriveFactory>();

        services.AddSingleton<ArchiveOne.Application.Interfaces.IEncoderFactory,
            ArchiveOne.Infrastructure.Factories.EncoderFactory>();

        services.AddSingleton<ArchiveOne.Application.Interfaces.IFileStorageService,
            ArchiveOne.Infrastructure.Services.LocalFileStorageService>();

        services.AddSingleton<ArchiveOne.Application.Interfaces.ISettingsService,
            ArchiveOne.Infrastructure.Services.JsonSettingsService>();

        // Note: ICdDrive is not registered here because it requires a specific drive path.
        // ViewModels will create instances as needed.

        // Use Cases
        services.AddTransient<ArchiveOne.Application.Interfaces.IRipDiscUseCase,
            ArchiveOne.Application.UseCases.RipDiscUseCase>();

        // Encoders
        services.AddTransient<ArchiveOne.Application.Interfaces.IEncoder, 
            ArchiveOne.Infrastructure.Encoders.WavEncoder>();

        // Phase 6: Metadata Services
        services.AddScoped<ArchiveOne.Application.Services.IMetadataService, 
            ArchiveOne.Application.Services.MetadataService>();
        services.AddScoped<ArchiveOne.Application.Interfaces.ITagWriter, 
            ArchiveOne.Infrastructure.Metadata.TagLibWriter>();

        // HttpClient for MusicBrainzClient with explicit named client
        // Note: Using Named Client pattern to ensure User-Agent is applied correctly
        const string MusicBrainzClientName = "MusicBrainz";
        
        services.AddHttpClient(MusicBrainzClientName)
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                var handler = new System.Net.Http.HttpClientHandler();
                
                // Force TLS 1.2 or higher
                handler.SslProtocols = System.Security.Authentication.SslProtocols.Tls12 | 
                                      System.Security.Authentication.SslProtocols.Tls13;
                
                // Enable automatic decompression (MusicBrainz recommended)
                handler.AutomaticDecompression = System.Net.DecompressionMethods.GZip | 
                                                System.Net.DecompressionMethods.Deflate;
                
                return handler;
            })
            .ConfigureHttpClient((sp, client) =>
            {
                // Set User-Agent (MusicBrainz requirement)
                // Format: AppName/Version (Contact)
                client.DefaultRequestHeaders.UserAgent.Clear();
                client.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "ArchiveOne/0.6.0 ( k.kanase1547@outlook.jp )"
                );
                
                // Set timeout
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .SetHandlerLifetime(TimeSpan.FromMinutes(5)); // HttpClient handler lifetime

        // Register MusicBrainzClient as Singleton for Rate Limiting
        // This ensures all requests share the same _rateLimiter and _lastRequestTime
        services.AddSingleton<ArchiveOne.Application.Interfaces.IMusicBrainzClient>(sp =>
        {
            var httpClientFactory = sp.GetRequiredService<System.Net.Http.IHttpClientFactory>();
            
            // IMPORTANT: Use the same name as defined above to get the configured client
            var httpClient = httpClientFactory.CreateClient(MusicBrainzClientName);
            
            var logger = sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ArchiveOne.Infrastructure.Metadata.MusicBrainzClient>>();
            return new ArchiveOne.Infrastructure.Metadata.MusicBrainzClient(httpClient, logger);
        });

        // ViewModels
        services.AddTransient<MainViewModel>();
        services.AddTransient<CdRipperViewModel>();
        services.AddTransient<MetadataViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Views
        services.AddTransient<MainWindow>();
    }
}
