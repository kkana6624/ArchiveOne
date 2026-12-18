using System.Net;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Domain.Services;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Metadata;

/// <summary>
/// HTTP client for the AccurateRip database, modelled on <see cref="MusicBrainzClient"/>.
/// </summary>
/// <remarks>
/// <para>
/// Requests <c>{BaseAddress}{AccurateRipDiscId.ToDatabasePath()}</c>. HTTP 404 means the disc is
/// not in the database; any other non-success status is an access failure (ADR 003 section 1.5,
/// from CUETools AccurateRip.cs lines 1330 to 1335 and arver database.py line 296).
/// </para>
/// <para>
/// Requests are spaced at least 0.5 s apart. No official interval is published; 0.5 s is what
/// CUETools uses (ADR 003 section 1.5, CUETools AccurateRip.cs lines 809 and 838 to 844).
/// </para>
/// <para>
/// When <see cref="AccurateRipClientOptions.Enabled"/> is false, no request is sent
/// (ADR 003 section 1.7, decision 1).
/// </para>
/// </remarks>
public sealed class AccurateRipClient : IAccurateRipClient
{
    private static readonly TimeSpan MinRequestInterval = TimeSpan.FromMilliseconds(500);

    private readonly HttpClient _httpClient;
    private readonly bool _enabled;
    private readonly Uri _baseAddress;
    private readonly ILogger<AccurateRipClient> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _rateLimiter = new(1, 1);
    private long? _lastRequestTimestamp;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccurateRipClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client. User-Agent and timeout are configured via DI.</param>
    /// <param name="options">Whether lookups are enabled, and the server root.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="timeProvider">
    /// The time provider used for rate limiting. Defaults to <see cref="TimeProvider.System"/>.
    /// </param>
    public AccurateRipClient(
        HttpClient httpClient,
        AccurateRipClientOptions options,
        ILogger<AccurateRipClient> logger,
        TimeProvider? timeProvider = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;

        var baseAddress = options.BaseAddress ?? throw new ArgumentException("BaseAddress is required.", nameof(options));
        if (!baseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("BaseAddress must be an absolute URI.", nameof(options));
        }

        _enabled = options.Enabled;
        _baseAddress = baseAddress.AbsoluteUri.EndsWith('/')
            ? baseAddress
            : new Uri(baseAddress.AbsoluteUri + "/");
    }

    /// <inheritdoc/>
    public async Task<Result<AccurateRipLookup>> LookupAsync(
        AccurateRipDiscId id,
        CancellationToken cancellationToken)
    {
        if (!_enabled)
        {
            _logger.LogInformation("AccurateRip lookup is disabled; no request sent");
            return AccurateRipLookup.Disabled;
        }

        var url = new Uri(_baseAddress, id.ToDatabasePath());

        try
        {
            await EnforceRateLimitAsync(cancellationToken);

            _logger.LogInformation("Querying AccurateRip: {Url}", url);

            using var response = await _httpClient.GetAsync(url, cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogInformation("Disc is not in the AccurateRip database: {Url}", url);
                return AccurateRipLookup.NotInDatabase;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("AccurateRip server error: {StatusCode}", response.StatusCode);
                return new Error(
                    ErrorCodes.AccurateRipServiceError,
                    $"AccurateRip server error: {(int)response.StatusCode} {response.StatusCode}");
            }

            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var parsed = AccurateRipResponseParser.Parse(body);
            if (parsed.IsFailure)
            {
                _logger.LogError("AccurateRip returned an invalid response: {Message}", parsed.Error!.Value.Message);
                return parsed.Error.Value;
            }

            _logger.LogInformation("AccurateRip returned {Count} chunk(s)", parsed.Value.Chunks.Count);
            return AccurateRipLookup.Found(parsed.Value);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Network error querying AccurateRip");
            return new Error(ErrorCodes.NetworkError, "Failed to connect to AccurateRip");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("AccurateRip query cancelled");
            throw; // Caller-requested cancellation propagates.
        }
        catch (OperationCanceledException ex)
        {
            // Not requested by the caller: HttpClient.Timeout elapsed.
            _logger.LogError(ex, "AccurateRip query timed out");
            return new Error(ErrorCodes.NetworkError, "AccurateRip request timed out");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error querying AccurateRip");
            return new Error(ErrorCodes.UnknownError, $"AccurateRip query failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Keeps at least <see cref="MinRequestInterval"/> between the starts of two requests.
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
}
