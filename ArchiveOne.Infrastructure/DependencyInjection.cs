using ArchiveOne.Application.Interfaces;
using ArchiveOne.Infrastructure.Encoders;
using ArchiveOne.Infrastructure.Factories;
using ArchiveOne.Infrastructure.Hardware;
using ArchiveOne.Infrastructure.Metadata;
using ArchiveOne.Infrastructure.Services;
using ArchiveOne.Infrastructure.Strategies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Polly;
using System.Net.Http;
using System.Threading.RateLimiting;

namespace ArchiveOne.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Hardware & File Services
        services.AddSingleton<IDriveDetectionService, WindowsDriveDetectionService>();
        services.AddSingleton<ICdDriveFactory, CdDriveFactory>();
        services.AddSingleton<IEncoderFactory, EncoderFactory>();
        services.AddSingleton<IFileStorageService, LocalFileStorageService>();
        services.AddSingleton<ISettingsService, JsonSettingsService>();

        // Strategies
        services.AddSingleton<IOutputPathStrategy, StandardOutputPathStrategy>();

        // Metadata & Tagging
        services.AddScoped<ITagWriter, TagLibWriter>();

        // Encoders
        services.AddTransient<IEncoder, WavEncoder>();

        // HTTP Client & Resilience
        const string MusicBrainzClientName = "MusicBrainz";

        services.AddHttpClient(MusicBrainzClientName)
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                var handler = new HttpClientHandler();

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
            .SetHandlerLifetime(TimeSpan.FromMinutes(5)) // HttpClient handler lifetime
            .AddResilienceHandler("custom-musicbrainz", builder =>
            {
                // 1. Rate Limiter: Strict 1 request per second (Fixed Window)
                builder.AddConcurrencyLimiter(new ConcurrencyLimiterOptions
                {
                    PermitLimit = 1,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 10
                });

                // 2. Retry: Handle transient errors (429, 503)
                builder.AddRetry(new Polly.Retry.RetryStrategyOptions<HttpResponseMessage>
                {
                    MaxRetryAttempts = 3,
                    BackoffType = Polly.DelayBackoffType.Exponential,
                    Delay = TimeSpan.FromSeconds(2),
                    ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                        .Handle<HttpRequestException>()
                        .HandleResult(r => r.StatusCode == System.Net.HttpStatusCode.TooManyRequests ||
                                           r.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
                });

                // 3. Timeout: Total request timeout
                builder.AddTimeout(TimeSpan.FromSeconds(30));
            });

        // Register MusicBrainzClient as Singleton for Rate Limiting
        // This ensures all requests share the same _rateLimiter and _lastRequestTime
        services.AddSingleton<IMusicBrainzClient>(sp =>
        {
            var httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();

            // IMPORTANT: Use the same name as defined above to get the configured client
            var httpClient = httpClientFactory.CreateClient(MusicBrainzClientName);

            var logger = sp.GetRequiredService<ILogger<MusicBrainzClient>>();
            return new MusicBrainzClient(httpClient, logger);
        });

        return services;
    }
}
