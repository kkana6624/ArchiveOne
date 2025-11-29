using FluentAssertions;
using NSubstitute;
using Microsoft.Extensions.Logging;
using ArchiveOne.Infrastructure.MusicBrainz;
using System.Net;
using System.Text;

namespace ArchiveOne.Tests.Infrastructure.MusicBrainz;

/// <summary>
/// Tests for MusicBrainzClient.
/// </summary>
public sealed class MusicBrainzClientTests : IDisposable
{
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
    public async Task LookupDiscAsync_ShouldRespectRateLimit()
    {
        // Arrange
        const string discId = "qOb7RUL1_W6dvoLbo4lN.7jzwAw-";
        _mockHandler.SetResponse(HttpStatusCode.OK, CreateSampleMusicBrainzResponse());

        // Act
        var startTime = DateTime.UtcNow;
        await _client.LookupDiscAsync(discId);
        await _client.LookupDiscAsync(discId);
        var elapsed = DateTime.UtcNow - startTime;

        // Assert: Should take at least 1 second due to rate limiting
        elapsed.TotalMilliseconds.Should().BeGreaterOrEqualTo(1000);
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
