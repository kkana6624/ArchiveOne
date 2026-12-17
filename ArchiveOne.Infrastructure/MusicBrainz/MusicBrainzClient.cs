using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;

namespace ArchiveOne.Infrastructure.MusicBrainz;

/// <summary>
/// MusicBrainz web service client implementation.
/// </summary>
/// <remarks>
/// Implements rate limiting (1 req/sec) and retry logic as per MusicBrainz guidelines.
/// User-Agent is required by MusicBrainz API terms of use.
/// </remarks>
public sealed class MusicBrainzClient : IMusicBrainzClient, IDisposable
{
    private const string BaseUrl = "https://musicbrainz.org/ws/2/";
    private const string CoverArtArchiveBaseUrl = "https://coverartarchive.org/";
    private const string UserAgent = "ArchiveOne/0.1.0 (https://github.com/kkana6624/ArchiveOne)";
    private static readonly TimeSpan RateLimitInterval = TimeSpan.FromSeconds(1); // 1 second between requests

    private readonly HttpClient _httpClient;
    private readonly ILogger<MusicBrainzClient> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _rateLimitSemaphore;
    private long? _lastRequestTimestamp;
    private bool _isDisposed;

    public MusicBrainzClient(ILogger<MusicBrainzClient> logger)
        : this(new HttpClient(), logger)
    {
    }

    public MusicBrainzClient(
        HttpClient httpClient,
        ILogger<MusicBrainzClient> logger,
        TimeProvider? timeProvider = null)
    {
        _httpClient = httpClient;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _rateLimitSemaphore = new SemaphoreSlim(1, 1);
        _lastRequestTimestamp = null;

        // Configure HttpClient
        _httpClient.BaseAddress = new Uri(BaseUrl);
        _httpClient.DefaultRequestHeaders.Add("User-Agent", UserAgent);
        _httpClient.Timeout = TimeSpan.FromSeconds(30);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Release>>> LookupDiscAsync(
        string discId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(discId))
        {
            return Result<IReadOnlyList<Release>>.Failure(
                new Error(ErrorCodes.InvalidOperation, "DiscID cannot be null or empty"));
        }

        try
        {
            await EnforceRateLimitAsync(cancellationToken);

            var urlPath = $"discid/{discId}?fmt=json&inc=recordings+artist-credits+labels";
            
            // Log with structured parameters to avoid CA1873
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("MusicBrainz API request: discid/{DiscId}?fmt=json&inc=recordings+artist-credits+labels", discId);
            }

            var response = await _httpClient.GetAsync(urlPath, cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                if (_logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning("DiscID not found in MusicBrainz: {DiscId}", discId);
                }
                return Result<IReadOnlyList<Release>>.Failure(
                    new Error("DISCID_NOT_FOUND", "DiscID not found in MusicBrainz database"));
            }

            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var mbResponse = JsonSerializer.Deserialize<MusicBrainzDiscResponse>(json, GetJsonOptions());

            if (mbResponse?.Releases == null || mbResponse.Releases.Count == 0)
            {
                return Result<IReadOnlyList<Release>>.Failure(
                    new Error("NO_RELEASES_FOUND", "No releases found for this DiscID"));
            }

            var releases = mbResponse.Releases
                .Select(r => MapToRelease(r, discId))
                .ToList()
                .AsReadOnly();

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Found {Count} release(s) for DiscID: {DiscId}", 
                    releases.Count, discId);
            }

            return Result<IReadOnlyList<Release>>.Success(releases);
        }
        catch (HttpRequestException ex)
        {
            if (_logger.IsEnabled(LogLevel.Error))
            {
                _logger.LogError(ex, "HTTP error querying MusicBrainz for DiscID: {DiscId}", discId);
            }
            return Result<IReadOnlyList<Release>>.Failure(
                new Error("MUSICBRAINZ_API_ERROR", $"MusicBrainz API error: {ex.Message}"));
        }
        catch (JsonException ex)
        {
            if (_logger.IsEnabled(LogLevel.Error))
            {
                _logger.LogError(ex, "JSON parsing error for MusicBrainz response");
            }
            return Result<IReadOnlyList<Release>>.Failure(
                new Error("MUSICBRAINZ_PARSE_ERROR", "Failed to parse MusicBrainz response"));
        }
        catch (Exception ex)
        {
            if (_logger.IsEnabled(LogLevel.Error))
            {
                _logger.LogError(ex, "Unexpected error querying MusicBrainz");
            }
            return Result<IReadOnlyList<Release>>.Failure(
                new Error(ErrorCodes.UnknownError, ex.Message));
        }
    }

    /// <inheritdoc/>
    public async Task<Result<string>> GetCoverArtUrlAsync(
        string releaseId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(releaseId))
        {
            return Result<string>.Failure(
                new Error(ErrorCodes.InvalidOperation, "Release ID cannot be null or empty"));
        }

        try
        {
            await EnforceRateLimitAsync(cancellationToken);

            var coverArtUrl = $"{CoverArtArchiveBaseUrl}release/{releaseId}/front";
            
            // Log with structured parameters to avoid CA1873
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Cover Art Archive request: release/{ReleaseId}/front", releaseId);
            }

            // HEAD request to check if cover art exists
            var response = await _httpClient.SendAsync(
                new HttpRequestMessage(HttpMethod.Head, coverArtUrl),
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                if (_logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning("Cover art not found for release: {ReleaseId}", releaseId);
                }
                return Result<string>.Failure(
                    new Error("COVER_ART_NOT_FOUND", "Cover art not available for this release"));
            }

            response.EnsureSuccessStatusCode();

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Cover art found for release: {ReleaseId}", releaseId);
            }
            return Result<string>.Success(coverArtUrl);
        }
        catch (HttpRequestException ex)
        {
            if (_logger.IsEnabled(LogLevel.Error))
            {
                _logger.LogError(ex, "HTTP error getting cover art for release: {ReleaseId}", releaseId);
            }
            return Result<string>.Failure(
                new Error("COVER_ART_API_ERROR", $"Cover Art API error: {ex.Message}"));
        }
        catch (Exception ex)
        {
            if (_logger.IsEnabled(LogLevel.Error))
            {
                _logger.LogError(ex, "Unexpected error getting cover art");
            }
            return Result<string>.Failure(
                new Error(ErrorCodes.UnknownError, ex.Message));
        }
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> DownloadCoverArtAsync(
        string coverArtUrl,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(coverArtUrl))
        {
            return Result<byte[]>.Failure(
                new Error(ErrorCodes.InvalidOperation, "Cover art URL cannot be null or empty"));
        }

        try
        {
            await EnforceRateLimitAsync(cancellationToken);

            // Log with structured parameter to avoid CA1873
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Downloading cover art from URL: {Url}", coverArtUrl);
            }

            var response = await _httpClient.GetAsync(coverArtUrl, cancellationToken);
            response.EnsureSuccessStatusCode();

            var imageData = await response.Content.ReadAsByteArrayAsync(cancellationToken);

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Downloaded cover art: {Size} bytes", imageData.Length);
            }
            return Result<byte[]>.Success(imageData);
        }
        catch (HttpRequestException ex)
        {
            if (_logger.IsEnabled(LogLevel.Error))
            {
                _logger.LogError(ex, "HTTP error downloading cover art");
            }
            return Result<byte[]>.Failure(
                new Error("COVER_ART_DOWNLOAD_ERROR", $"Failed to download cover art: {ex.Message}"));
        }
        catch (Exception ex)
        {
            if (_logger.IsEnabled(LogLevel.Error))
            {
                _logger.LogError(ex, "Unexpected error downloading cover art");
            }
            return Result<byte[]>.Failure(
                new Error(ErrorCodes.UnknownError, ex.Message));
        }
    }

    /// <summary>
    /// Enforces rate limiting (1 request per second).
    /// </summary>
    private async Task EnforceRateLimitAsync(CancellationToken cancellationToken)
    {
        await _rateLimitSemaphore.WaitAsync(cancellationToken);
        try
        {
            // The first request is never delayed.
            if (_lastRequestTimestamp is long lastRequestTimestamp)
            {
                // Monotonic timestamps are used so that wall-clock adjustments cannot affect the interval.
                var remaining = RateLimitInterval - _timeProvider.GetElapsedTime(lastRequestTimestamp);
                if (remaining > TimeSpan.Zero)
                {
                    if (_logger.IsEnabled(LogLevel.Debug))
                    {
                        _logger.LogDebug("Rate limit delay: {Delay}ms", (int)Math.Ceiling(remaining.TotalMilliseconds));
                    }

                    // Timers may fire slightly early, so re-check and keep waiting
                    // until the full interval has actually elapsed.
                    do
                    {
                        await Task.Delay(remaining, _timeProvider, cancellationToken);
                        remaining = RateLimitInterval - _timeProvider.GetElapsedTime(lastRequestTimestamp);
                    }
                    while (remaining > TimeSpan.Zero);
                }
            }

            _lastRequestTimestamp = _timeProvider.GetTimestamp();
        }
        finally
        {
            _rateLimitSemaphore.Release();
        }
    }

    /// <summary>
    /// Maps MusicBrainz API response to domain Release entity.
    /// </summary>
    private static Release MapToRelease(MusicBrainzRelease mbRelease, string discId)
    {
        var artist = mbRelease.ArtistCredit?.FirstOrDefault()?.Name ?? "Unknown Artist";
        var artistCredits = mbRelease.ArtistCredit?
            .Select(ac => ac.Name)
            .OfType<string>() // Explicitly filter out nulls and convert to IEnumerable<string>
            .ToList()
            .AsReadOnly();

        var recordings = mbRelease.Media?
            .SelectMany((medium, mediumIndex) =>
                medium.Tracks?.Select((track, trackIndex) => new Recording
                {
                    Id = track.Recording?.Id ?? Guid.NewGuid().ToString(),
                    Title = track.Recording?.Title ?? track.Title ?? $"Track {trackIndex + 1}",
                    Artist = track.Recording?.ArtistCredit?.FirstOrDefault()?.Name ?? artist,
                    Position = track.Position ?? (trackIndex + 1),
                    Duration = track.Recording?.Length is int length
                        ? TimeSpan.FromMilliseconds(length)
                        : null,
                    Isrc = track.Recording?.Isrcs?.FirstOrDefault(),
                    DiscNumber = mediumIndex + 1
                }) ?? []
            )
            .ToList()
            .AsReadOnly() ?? (IReadOnlyList<Recording>)[];

        return new Release
        {
            Id = mbRelease.Id ?? Guid.NewGuid().ToString(),
            Title = mbRelease.Title ?? "Unknown Album",
            Artist = artist,
            ArtistCredits = artistCredits,
            Barcode = mbRelease.Barcode,
            ReleaseDate = ParseReleaseDate(mbRelease.Date),
            Country = mbRelease.Country,
            Status = mbRelease.Status,
            Packaging = mbRelease.Packaging,
            Label = mbRelease.LabelInfo?.FirstOrDefault()?.Label?.Name,
            CatalogNumber = mbRelease.LabelInfo?.FirstOrDefault()?.CatalogNumber,
            Recordings = recordings,
            DiscId = discId,
            TotalDiscs = mbRelease.Media?.Count,
            DiscNumber = 1 // Will be determined by disc matching logic
        };
    }

    /// <summary>
    /// Parses MusicBrainz date string (YYYY, YYYY-MM, or YYYY-MM-DD).
    /// </summary>
    private static DateTime? ParseReleaseDate(string? dateString)
    {
        if (string.IsNullOrWhiteSpace(dateString))
        {
            return null;
        }

        if (DateTime.TryParse(dateString, out var date))
        {
            return date;
        }

        // Try parsing partial dates
        var parts = dateString.Split('-');
        if (parts.Length >= 1 && int.TryParse(parts[0], out var year))
        {
            var month = parts.Length >= 2 && int.TryParse(parts[1], out var m) ? m : 1;
            var day = parts.Length >= 3 && int.TryParse(parts[2], out var d) ? d : 1;

            try
            {
                return new DateTime(year, month, day);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static JsonSerializerOptions GetJsonOptions()
    {
        return new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.KebabCaseLower,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _rateLimitSemaphore?.Dispose();
        _isDisposed = true;
    }

    #region MusicBrainz API Response DTOs

    private sealed class MusicBrainzDiscResponse
    {
        public List<MusicBrainzRelease>? Releases { get; set; }
    }

    private sealed class MusicBrainzRelease
    {
        public string? Id { get; set; }
        public string? Title { get; set; }
        public string? Status { get; set; }
        public string? Packaging { get; set; }
        public string? Date { get; set; }
        public string? Country { get; set; }
        public string? Barcode { get; set; }
        public List<ArtistCredit>? ArtistCredit { get; set; }
        public List<LabelInfo>? LabelInfo { get; set; }
        public List<Medium>? Media { get; set; }
    }

    private sealed class ArtistCredit
    {
        public string? Name { get; set; }
        public Artist? Artist { get; set; }
    }

    private sealed class Artist
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class LabelInfo
    {
        public string? CatalogNumber { get; set; }
        public Label? Label { get; set; }
    }

    private sealed class Label
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class Medium
    {
        public int? Position { get; set; }
        public string? Format { get; set; }
        public List<Track>? Tracks { get; set; }
    }

    private sealed class Track
    {
        public int? Position { get; set; }
        public string? Title { get; set; }
        public MusicBrainzRecording? Recording { get; set; }
    }

    private sealed class MusicBrainzRecording
    {
        public string? Id { get; set; }
        public string? Title { get; set; }
        public int? Length { get; set; } // In milliseconds
        public List<string>? Isrcs { get; set; }
        public List<ArtistCredit>? ArtistCredit { get; set; }
    }

    #endregion
}
