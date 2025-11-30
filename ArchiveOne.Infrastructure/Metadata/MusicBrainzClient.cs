using System.Net;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Metadata;

/// <summary>
/// MusicBrainz web service client implementation.
/// Handles DiscID lookups and cover art retrieval with rate limiting.
/// </summary>
public sealed class MusicBrainzClient : IMusicBrainzClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<MusicBrainzClient> _logger;
    private readonly SemaphoreSlim _rateLimiter = new(1, 1);
    private DateTime _lastRequestTime = DateTime.MinValue;

    private const string BaseUrl = "https://musicbrainz.org/ws/2/";
    private const string CoverArtBaseUrl = "https://coverartarchive.org/";
    private const int MinRequestIntervalMs = 1000; // 1 second

    /// <summary>
    /// Initializes a new instance of the <see cref="MusicBrainzClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    public MusicBrainzClient(HttpClient httpClient, ILogger<MusicBrainzClient> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Set required User-Agent as per MusicBrainz API guidelines
        _httpClient.DefaultRequestHeaders.UserAgent.Clear();
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "ArchiveOne/0.6.0 (https://github.com/yourorg/archiveone; contact@example.com)"
        );
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Release>>> LookupDiscAsync(
        string discId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnforceRateLimitAsync(cancellationToken);

            var url = $"{BaseUrl}discid/{discId}?inc=recordings+artist-credits+release-groups&fmt=json";

            _logger.LogInformation("Querying MusicBrainz for DiscID: {DiscId}", discId);

            var response = await _httpClient.GetAsync(url, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    _logger.LogWarning("No releases found for DiscID: {DiscId}", discId);
                    return Result<IReadOnlyList<Release>>.Failure(
                        new Error(
                            ErrorCodes.MetadataNotFound,
                            "No releases found in MusicBrainz database")
                    );
                }

                _logger.LogError("MusicBrainz API error: {StatusCode}", response.StatusCode);
                return Result<IReadOnlyList<Release>>.Failure(
                    new Error(
                        ErrorCodes.MetadataServiceError,
                        $"MusicBrainz API error: {response.StatusCode}")
                );
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);

            // TODO: Implement JSON parsing in Step 6.6
            // For now, return empty list for successful responses
            var releases = new List<Release>().AsReadOnly();

            _logger.LogInformation("Found {Count} release(s) for DiscID: {DiscId}",
                releases.Count, discId);

            return Result<IReadOnlyList<Release>>.Success(releases);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Network error querying MusicBrainz");
            return Result<IReadOnlyList<Release>>.Failure(
                new Error(
                    ErrorCodes.NetworkError,
                    "Failed to connect to MusicBrainz")
            );
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("MusicBrainz query cancelled");
            throw; // Rethrow cancellation exceptions
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error querying MusicBrainz");
            return Result<IReadOnlyList<Release>>.Failure(
                new Error(
                    ErrorCodes.UnexpectedError,
                    $"MusicBrainz query failed: {ex.Message}")
            );
        }
    }

    /// <inheritdoc/>
    public async Task<Result<string>> GetCoverArtUrlAsync(
        string releaseId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnforceRateLimitAsync(cancellationToken);

            var url = $"{CoverArtBaseUrl}release/{releaseId}";

            _logger.LogInformation("Checking cover art for release: {ReleaseId}", releaseId);

            // HEAD request to check if cover art exists
            var request = new HttpRequestMessage(HttpMethod.Head, url);
            var response = await _httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("No cover art found for release: {ReleaseId}", releaseId);
                return Result<string>.Failure(
                    new Error(
                        ErrorCodes.CoverArtNotFound,
                        "No cover art available")
                );
            }

            // Return front-500 URL (500px version)
            var coverArtUrl = $"{url}/front-500";
            return Result<string>.Success(coverArtUrl);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking cover art");
            return Result<string>.Failure(
                new Error(
                    ErrorCodes.CoverArtError,
                    $"Cover art check failed: {ex.Message}")
            );
        }
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> DownloadCoverArtAsync(
        string coverArtUrl,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnforceRateLimitAsync(cancellationToken);

            _logger.LogInformation("Downloading cover art from: {Url}", coverArtUrl);

            var imageData = await _httpClient.GetByteArrayAsync(coverArtUrl, cancellationToken);

            _logger.LogInformation("Downloaded cover art: {Size} bytes", imageData.Length);

            return Result<byte[]>.Success(imageData);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error downloading cover art");
            return Result<byte[]>.Failure(
                new Error(
                    ErrorCodes.CoverArtDownloadError,
                    $"Cover art download failed: {ex.Message}")
            );
        }
    }

    /// <summary>
    /// Enforces MusicBrainz rate limiting (1 request per second).
    /// </summary>
    private async Task EnforceRateLimitAsync(CancellationToken cancellationToken)
    {
        await _rateLimiter.WaitAsync(cancellationToken);

        try
        {
            var timeSinceLastRequest = DateTime.UtcNow - _lastRequestTime;
            var delay = MinRequestIntervalMs - (int)timeSinceLastRequest.TotalMilliseconds;

            if (delay > 0)
            {
                _logger.LogDebug("Rate limiting: waiting {Delay}ms", delay);
                await Task.Delay(delay, cancellationToken);
            }

            _lastRequestTime = DateTime.UtcNow;
        }
        finally
        {
            _rateLimiter.Release();
        }
    }
}
