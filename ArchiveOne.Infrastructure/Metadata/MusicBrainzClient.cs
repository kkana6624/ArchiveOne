using System.Globalization;
using System.Net;
using System.Text.Json;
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
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _rateLimiter = new(1, 1);
    private long? _lastRequestTimestamp;

    private const string BaseUrl = "https://musicbrainz.org/ws/2/";
    private const string CoverArtBaseUrl = "https://coverartarchive.org/";
    private static readonly TimeSpan MinRequestInterval = TimeSpan.FromSeconds(1);
    private static readonly string[] ReleaseDateFormats = ["yyyy-MM-dd", "yyyy-MM", "yyyy"];

    /// <summary>
    /// Initializes a new instance of the <see cref="MusicBrainzClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="timeProvider">
    /// The time provider used for rate limiting. Defaults to <see cref="TimeProvider.System"/>.
    /// </param>
    public MusicBrainzClient(
        HttpClient httpClient,
        ILogger<MusicBrainzClient> logger,
        TimeProvider? timeProvider = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;

        // User-Agent is configured via DI (App.xaml.cs)
        // No need to set it here to avoid overwriting the DI configuration
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Release>>> LookupDiscAsync(
        string discId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnforceRateLimitAsync(cancellationToken);

            var url = $"{BaseUrl}discid/{discId}?inc=recordings+artist-credits+release-groups+discids+isrcs&fmt=json";

            _logger.LogInformation("Querying MusicBrainz for DiscID: {DiscId}", discId);

            using var response = await _httpClient.GetAsync(url, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    _logger.LogWarning("No releases found for DiscID: {DiscId}", discId);
                    return Result<IReadOnlyList<Release>>.Failure(
                        new Error(
                            ErrorCodes.MetadataNotFound,
                            "No releases found in MusicBrainz database")
                    );
                }

                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    _logger.LogError("Bad Request (400) for DiscID: {DiscId}. Response: {Response}", discId, errorBody);
                    return Result<IReadOnlyList<Release>>.Failure(
                        new Error(
                            ErrorCodes.MetadataServiceError,
                            $"Invalid DiscID format: {errorBody}")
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
            var releasesResult = ParseReleases(json, discId);
            if (releasesResult.IsFailure)
            {
                return releasesResult;
            }

            _logger.LogInformation("Found {Count} release(s) for DiscID: {DiscId}",
                releasesResult.Value.Count, discId);

            return releasesResult;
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("MusicBrainz query cancelled");
            throw; // Caller-requested cancellation propagates.
        }
        catch (OperationCanceledException ex)
        {
            // Not requested by the caller: HttpClient.Timeout elapsed.
            _logger.LogError(ex, "MusicBrainz query timed out");
            return Result<IReadOnlyList<Release>>.Failure(
                new Error(
                    ErrorCodes.NetworkError,
                    "MusicBrainz request timed out")
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error querying MusicBrainz");
            return Result<IReadOnlyList<Release>>.Failure(
                new Error(
                    ErrorCodes.UnknownError,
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
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await _httpClient.SendAsync(request, cancellationToken);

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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Cover art check cancelled");
            throw; // Caller-requested cancellation propagates.
        }
        catch (OperationCanceledException ex)
        {
            // Not requested by the caller: HttpClient.Timeout elapsed.
            _logger.LogError(ex, "Cover art check timed out");
            return Result<string>.Failure(
                new Error(
                    ErrorCodes.CoverArtError,
                    "Cover art check timed out")
            );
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Cover art download cancelled");
            throw; // Caller-requested cancellation propagates.
        }
        catch (OperationCanceledException ex)
        {
            // Not requested by the caller: HttpClient.Timeout elapsed.
            _logger.LogError(ex, "Cover art download timed out");
            return Result<byte[]>.Failure(
                new Error(
                    ErrorCodes.CoverArtDownloadError,
                    "Cover art download timed out")
            );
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
            // The first request is never delayed.
            if (_lastRequestTimestamp is long lastRequestTimestamp)
            {
                // Monotonic timestamps are used so that wall-clock adjustments cannot affect the interval.
                var remaining = MinRequestInterval - _timeProvider.GetElapsedTime(lastRequestTimestamp);

                // Timers may fire slightly early, so re-check and keep waiting
                // until the full interval has actually elapsed.
                while (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining, _timeProvider, cancellationToken);
                    remaining = MinRequestInterval - _timeProvider.GetElapsedTime(lastRequestTimestamp);
                }
            }

            _lastRequestTimestamp = _timeProvider.GetTimestamp();
        }
        finally
        {
            _rateLimiter.Release();
        }
    }

    /// <summary>
    /// Parses MusicBrainz JSON response into Release objects.
    /// </summary>
    private Result<IReadOnlyList<Release>> ParseReleases(string json, string discId)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (!root.TryGetProperty("releases", out var releasesElement))
            {
                return Result<IReadOnlyList<Release>>.Success(new List<Release>().AsReadOnly());
            }

            var releases = new List<Release>();

            foreach (var releaseElement in releasesElement.EnumerateArray())
            {
                var release = ParseRelease(releaseElement, discId);
                if (release != null)
                {
                    releases.Add(release);
                }
            }

            return Result<IReadOnlyList<Release>>.Success(releases.AsReadOnly());
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Failed to parse MusicBrainz JSON response");
            return Result<IReadOnlyList<Release>>.Failure(
                new Error(
                    ErrorCodes.MetadataServiceError,
                    $"MusicBrainz returned an invalid response: {ex.Message}"));
        }
    }

    /// <summary>
    /// Parses a single Release from JSON.
    /// </summary>
    private Release? ParseRelease(JsonElement releaseElement, string discId)
    {
        try
        {
            var id = releaseElement.GetProperty("id").GetString();
            var title = releaseElement.GetProperty("title").GetString();

            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title))
            {
                return null;
            }

            // Parse artist
            var artist = "Unknown Artist";
            if (releaseElement.TryGetProperty("artist-credit", out var artistCreditElement)
                && artistCreditElement.ValueKind == JsonValueKind.Array)
            {
                var firstCredit = artistCreditElement.EnumerateArray().FirstOrDefault();
                if (firstCredit.ValueKind != JsonValueKind.Undefined)
                {
                    artist = firstCredit.GetProperty("name").GetString() ?? artist;
                }
            }

            // Parse date
            DateTime? releaseDate = null;
            if (releaseElement.TryGetProperty("date", out var dateElement))
            {
                releaseDate = ParseReleaseDate(dateElement.GetString());
            }

            // Parse barcode
            string? barcode = null;
            if (releaseElement.TryGetProperty("barcode", out var barcodeElement))
            {
                barcode = barcodeElement.GetString();
            }

            // Parse country
            string? country = null;
            if (releaseElement.TryGetProperty("country", out var countryElement))
            {
                country = countryElement.GetString();
            }

            // Parse recordings from media
            var recordings = ParseRecordings(releaseElement, discId);
            if (recordings is null) return null;

            return new Release
            {
                Id = id,
                Title = title,
                Artist = artist,
                ReleaseDate = releaseDate,
                Barcode = barcode,
                Country = country,
                Recordings = recordings,
                DiscId = discId,
                DiscNumber = recordings.FirstOrDefault()?.DiscNumber,
                TotalDiscs = releaseElement.TryGetProperty("media", out var media) ? media.GetArrayLength() : 1
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse individual release");
            return null;
        }
    }

    /// <summary>
    /// Parses a MusicBrainz date string (YYYY, YYYY-MM, or YYYY-MM-DD).
    /// Missing month and day components default to 1.
    /// </summary>
    private static DateTime? ParseReleaseDate(string? dateString)
    {
        if (string.IsNullOrWhiteSpace(dateString))
        {
            return null;
        }

        return DateTime.TryParseExact(
            dateString.Trim(),
            ReleaseDateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date)
            ? date
            : null;
    }

    /// <summary>
    /// Parses recordings from media tracks.
    /// </summary>
    private IReadOnlyList<Recording>? ParseRecordings(JsonElement releaseElement, string discId)
    {
        var recordings = new List<Recording>();

        if (!releaseElement.TryGetProperty("media", out var mediaElement))
        {
            return recordings.AsReadOnly();
        }

        var media = mediaElement.EnumerateArray().ToArray();
        var selected = media.Where(m => m.TryGetProperty("discs", out var discs)
            && discs.EnumerateArray().Any(d => d.TryGetProperty("id", out var id) && id.GetString() == discId)).ToArray();
        if (selected.Length == 0)
        {
            if (media.Length != 1 || (media[0].TryGetProperty("discs", out var knownDiscs) && knownDiscs.GetArrayLength() > 0)) return null;
            selected = media; // A single-medium response may omit its disc-id list.
        }
        foreach (var medium in selected.Take(1))
        {
            if (!medium.TryGetProperty("tracks", out var tracksElement))
            {
                continue;
            }

            foreach (var trackElement in tracksElement.EnumerateArray())
            {
                var recording = ParseRecording(trackElement);
                if (recording != null)
                {
                    recordings.Add(recording with { DiscNumber = medium.TryGetProperty("position", out var number) && number.ValueKind == JsonValueKind.Number ? number.GetInt32() : 1 });
                }
            }
        }

        return recordings.AsReadOnly();
    }

    private static string? ReadArtistCredit(JsonElement element)
    {
        if (!element.TryGetProperty("artist-credit", out var credits) || credits.ValueKind != JsonValueKind.Array) return null;
        return string.Concat(credits.EnumerateArray().Select(credit =>
            (credit.TryGetProperty("name", out var name) ? name.GetString()
                : credit.TryGetProperty("artist", out var artist) && artist.TryGetProperty("name", out var artistName) ? artistName.GetString() : string.Empty)
            + (credit.TryGetProperty("joinphrase", out var join) ? join.GetString() : string.Empty)));
    }

    /// <summary>
    /// Parses a single Recording from track JSON.
    /// </summary>
    private Recording? ParseRecording(JsonElement trackElement)
    {
        try
        {
            if (!trackElement.TryGetProperty("recording", out var recordingElement))
            {
                return null;
            }

            var id = recordingElement.GetProperty("id").GetString();
            var title = trackElement.GetProperty("title").GetString();
            var position = trackElement.GetProperty("position").GetInt32();

            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title))
            {
                return null;
            }

            // Parse duration (in milliseconds)
            TimeSpan? duration = null;
            if (trackElement.TryGetProperty("length", out var lengthElement)
                && lengthElement.ValueKind == JsonValueKind.Number)
            {
                var lengthMs = lengthElement.GetInt32();
                duration = TimeSpan.FromMilliseconds(lengthMs);
            }

            // Artist defaults to track artist or empty
            var artist = ReadArtistCredit(trackElement) ?? ReadArtistCredit(recordingElement) ?? string.Empty;

            // ISRCs are returned on the recording when "isrcs" is included in the lookup.
            string? isrc = null;
            if (recordingElement.TryGetProperty("isrcs", out var isrcsElement)
                && isrcsElement.ValueKind == JsonValueKind.Array)
            {
                isrc = isrcsElement.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString())
                    .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
            }

            return new Recording
            {
                Id = id,
                Title = title,
                Artist = artist,
                Position = position,
                Duration = duration,
                Isrc = isrc
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse individual recording");
            return null;
        }
    }
}
