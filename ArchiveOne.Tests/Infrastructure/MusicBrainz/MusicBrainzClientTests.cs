using FluentAssertions;
using NSubstitute;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using ArchiveOne.Infrastructure.MusicBrainz;
using System.Net;
using System.Text;

namespace ArchiveOne.Tests.Infrastructure.MusicBrainz;

/// <summary>
/// Tests for MusicBrainzClient.
/// </summary>
public sealed class MusicBrainzClientTests : IDisposable
{
    // Real-time upper bound used only to fail fast if a request never completes.
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    private readonly ILogger<MusicBrainzClient> _logger;
    private readonly HttpMessageHandlerMock _mockHandler;
    private readonly HttpClient _httpClient;
    private readonly MusicBrainzClient _client;

    public MusicBrainzClientTests()
    {
        _logger = Substitute.For<ILogger<MusicBrainzClient>>();
        _mockHandler = new HttpMessageHandlerMock();
        _httpClient = new HttpClient(_mockHandler);
        _client = new MusicBrainzClient(_httpClient, _logger);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnReleases_WhenDiscIdIsFound()
    {
        // Arrange
        const string discId = "qOb7RUL1_W6dvoLbo4lN.7jzwAw-";
        var jsonResponse = CreateSampleMusicBrainzResponse();
        
        _mockHandler.SetResponse(HttpStatusCode.OK, jsonResponse);

        // Act
        var result = await _client.LookupDiscAsync(discId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();
        result.Value.Should().HaveCountGreaterThan(0);
        
        var release = result.Value[0];
        release.Title.Should().NotBeNullOrEmpty();
        release.Artist.Should().NotBeNullOrEmpty();
        release.Recordings.Should().NotBeNull();
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnFailure_WhenDiscIdNotFound()
    {
        // Arrange
        const string discId = "invalidDiscId12345678901234";
        
        _mockHandler.SetResponse(HttpStatusCode.NotFound, string.Empty);

        // Act
        var result = await _client.LookupDiscAsync(discId);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be("DISCID_NOT_FOUND");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnFailure_WhenDiscIdIsEmpty()
    {
        // Act
        var result = await _client.LookupDiscAsync(string.Empty);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Message.Should().Contain("cannot be null or empty");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldHandleHttpErrors()
    {
        // Arrange
        const string discId = "validDiscId123456789012345";
        
        _mockHandler.SetResponse(HttpStatusCode.ServiceUnavailable, string.Empty);

        // Act
        var result = await _client.LookupDiscAsync(discId);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be("MUSICBRAINZ_API_ERROR");
    }

    [Fact]
    public async Task GetCoverArtUrlAsync_ShouldReturnUrl_WhenCoverArtExists()
    {
        // Arrange
        const string releaseId = "12345678-1234-1234-1234-123456789012";
        
        _mockHandler.SetResponse(HttpStatusCode.OK, string.Empty);

        // Act
        var result = await _client.GetCoverArtUrlAsync(releaseId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain(releaseId);
        result.Value.Should().Contain("coverartarchive.org");
    }

    [Fact]
    public async Task GetCoverArtUrlAsync_ShouldReturnFailure_WhenCoverArtNotFound()
    {
        // Arrange
        const string releaseId = "12345678-1234-1234-1234-123456789012";
        
        _mockHandler.SetResponse(HttpStatusCode.NotFound, string.Empty);

        // Act
        var result = await _client.GetCoverArtUrlAsync(releaseId);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be("COVER_ART_NOT_FOUND");
    }

    [Fact]
    public async Task DownloadCoverArtAsync_ShouldReturnImageData_WhenSuccessful()
    {
        // Arrange
        const string coverArtUrl = "https://coverartarchive.org/release/test/front";
        var imageData = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }; // JPEG header
        
        _mockHandler.SetResponse(HttpStatusCode.OK, imageData);

        // Act
        var result = await _client.DownloadCoverArtAsync(coverArtUrl);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(imageData);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldNotDelay_WhenFirstRequest()
    {
        // Arrange
        const string discId = "qOb7RUL1_W6dvoLbo4lN.7jzwAw-";
        var timeProvider = new FakeTimeProvider();
        using var handler = new HttpMessageHandlerMock();
        handler.SetResponse(HttpStatusCode.OK, CreateSampleMusicBrainzResponse());
        using var httpClient = new HttpClient(handler);
        using var client = new MusicBrainzClient(httpClient, _logger, timeProvider);

        // Act: fake time is never advanced, so any rate limit delay would never complete
        var result = await client.LookupDiscAsync(discId).WaitAsync(TestTimeout);

        // Assert
        result.IsSuccess.Should().BeTrue();
        handler.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldDelaySecondRequest_WhenLessThanOneSecondHasElapsed()
    {
        // Arrange
        const string discId = "qOb7RUL1_W6dvoLbo4lN.7jzwAw-";
        var timeProvider = new FakeTimeProvider();
        using var handler = new HttpMessageHandlerMock();
        handler.SetResponse(HttpStatusCode.OK, CreateSampleMusicBrainzResponse());
        using var httpClient = new HttpClient(handler);
        using var client = new MusicBrainzClient(httpClient, _logger, timeProvider);

        await client.LookupDiscAsync(discId).WaitAsync(TestTimeout);

        // Act: the uncontended semaphore is acquired synchronously, so the delay timer
        // is registered with the fake time provider before LookupDiscAsync returns.
        var secondRequest = client.LookupDiscAsync(discId);
        var countBeforeAdvance = handler.RequestCount;
        timeProvider.Advance(TimeSpan.FromMilliseconds(999));
        var completedBeforeOneSecond = secondRequest.IsCompleted;
        var countBeforeOneSecond = handler.RequestCount;
        timeProvider.Advance(TimeSpan.FromMilliseconds(1));
        var result = await secondRequest.WaitAsync(TestTimeout);

        // Assert
        countBeforeAdvance.Should().Be(1);
        completedBeforeOneSecond.Should().BeFalse();
        countBeforeOneSecond.Should().Be(1);
        result.IsSuccess.Should().BeTrue();
        handler.RequestCount.Should().Be(2);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldNotDelay_WhenOneSecondHasAlreadyElapsed()
    {
        // Arrange
        const string discId = "qOb7RUL1_W6dvoLbo4lN.7jzwAw-";
        var timeProvider = new FakeTimeProvider();
        using var handler = new HttpMessageHandlerMock();
        handler.SetResponse(HttpStatusCode.OK, CreateSampleMusicBrainzResponse());
        using var httpClient = new HttpClient(handler);
        using var client = new MusicBrainzClient(httpClient, _logger, timeProvider);

        await client.LookupDiscAsync(discId).WaitAsync(TestTimeout);
        timeProvider.Advance(TimeSpan.FromSeconds(1));

        // Act: fake time is not advanced any further, so a delay would never complete
        var result = await client.LookupDiscAsync(discId).WaitAsync(TestTimeout);

        // Assert
        result.IsSuccess.Should().BeTrue();
        handler.RequestCount.Should().Be(2);
    }

    public void Dispose()
    {
        _client?.Dispose();
        _httpClient?.Dispose();
        _mockHandler?.Dispose();
    }

    private static string CreateSampleMusicBrainzResponse()
    {
        return """
        {
            "releases": [
                {
                    "id": "12345678-1234-1234-1234-123456789012",
                    "title": "Test Album",
                    "status": "Official",
                    "date": "2024-01-01",
                    "country": "US",
                    "barcode": "1234567890123",
                    "artist-credit": [
                        {
                            "name": "Test Artist"
                        }
                    ],
                    "label-info": [
                        {
                            "catalog-number": "TEST001",
                            "label": {
                                "name": "Test Label"
                            }
                        }
                    ],
                    "media": [
                        {
                            "position": 1,
                            "format": "CD",
                            "tracks": [
                                {
                                    "position": 1,
                                    "title": "Track 1",
                                    "recording": {
                                        "id": "rec12345-1234-1234-1234-123456789012",
                                        "title": "Track 1",
                                        "length": 180000,
                                        "isrcs": ["USTEST1234567"]
                                    }
                                }
                            ]
                        }
                    ]
                }
            ]
        }
        """;
    }

    /// <summary>
    /// Mock HttpMessageHandler for testing HTTP requests.
    /// </summary>
    private sealed class HttpMessageHandlerMock : HttpMessageHandler
    {
        private HttpStatusCode _statusCode = HttpStatusCode.OK;
        private string _content = string.Empty;
        private byte[]? _binaryContent;
        private int _requestCount;

        public int RequestCount => Volatile.Read(ref _requestCount);

        public void SetResponse(HttpStatusCode statusCode, string content)
        {
            _statusCode = statusCode;
            _content = content;
            _binaryContent = null;
        }

        public void SetResponse(HttpStatusCode statusCode, byte[] content)
        {
            _statusCode = statusCode;
            _binaryContent = content;
            _content = string.Empty;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requestCount);
            var response = new HttpResponseMessage(_statusCode);

            if (_binaryContent != null)
            {
                response.Content = new ByteArrayContent(_binaryContent);
            }
            else if (!string.IsNullOrEmpty(_content))
            {
                response.Content = new StringContent(_content, Encoding.UTF8, "application/json");
            }

            return Task.FromResult(response);
        }
    }
}
