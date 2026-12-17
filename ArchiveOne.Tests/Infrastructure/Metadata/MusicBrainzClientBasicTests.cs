using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ArchiveOne.Domain.Common;
using ArchiveOne.Infrastructure.Metadata;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests for MusicBrainzClient basic structure.
/// Focuses on HTTP client setup, User-Agent, and rate limiting.
/// JSON parsing is tested separately in Step 6.6.
/// </summary>
public class MusicBrainzClientBasicTests
{
    // Real-time upper bound used only to fail fast if a request never completes.
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void Constructor_ShouldPreserveConfiguredUserAgent()
    {
        // Arrange
        var httpClient = new HttpClient();
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();

        // Act
        httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ArchiveOne-Tests/1.0");
        var client = new MusicBrainzClient(httpClient, logger);

        // Assert
        httpClient.DefaultRequestHeaders.UserAgent.Should().NotBeEmpty();
        httpClient.DefaultRequestHeaders.UserAgent.ToString()
            .Should().Contain("ArchiveOne");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldNotDelay_WhenFirstRequest()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK);
        using var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger, timeProvider);

        // Act: fake time is never advanced, so any rate limit delay would never complete
        var result = await client.LookupDiscAsync("disc1").WaitAsync(TestTimeout);

        // Assert
        result.IsSuccess.Should().BeTrue();
        handler.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldDelaySecondRequest_WhenLessThanOneSecondHasElapsed()
    {
        // Arrange
        var timeProvider = new FakeTimeProvider();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK);
        using var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger, timeProvider);

        await client.LookupDiscAsync("disc1").WaitAsync(TestTimeout);

        // Act: the uncontended semaphore is acquired synchronously, so the delay timer
        // is registered with the fake time provider before LookupDiscAsync returns.
        var secondRequest = client.LookupDiscAsync("disc2");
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
        var timeProvider = new FakeTimeProvider();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK);
        using var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger, timeProvider);

        await client.LookupDiscAsync("disc1").WaitAsync(TestTimeout);
        timeProvider.Advance(TimeSpan.FromSeconds(1));

        // Act: fake time is not advanced any further, so a delay would never complete
        var result = await client.LookupDiscAsync("disc2").WaitAsync(TestTimeout);

        // Assert
        result.IsSuccess.Should().BeTrue();
        handler.RequestCount.Should().Be(2);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnError_When404()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.NotFound);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("non-existent-disc-id");

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.MetadataNotFound);
        result.Error.Value.Message.Should().Contain("No releases found");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnError_WhenServiceError()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.InternalServerError);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.LookupDiscAsync("test-disc-id");

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.MetadataServiceError);
        result.Error.Value.Message.Should().Contain("API error");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldCallCorrectEndpoint()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);
        var discId = "IeldkVfIh1wep_M8CMuDvMUWsqM-";

        // Act
        await client.LookupDiscAsync(discId);

        // Assert
        handler.LastRequestUri.Should().NotBeNull();
        handler.LastRequestUri!.ToString().Should().Contain($"discid/{discId}");
        handler.LastRequestUri.ToString().Should().Contain("inc=recordings+artist-credits");
        handler.LastRequestUri.ToString().Should().Contain("+isrcs");
        handler.LastRequestUri.ToString().Should().Contain("fmt=json");
    }

    [Fact]
    public async Task GetCoverArtUrlAsync_ShouldReturnError_When404()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.NotFound);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.GetCoverArtUrlAsync("123e4567-e89b-12d3-a456-426614174000");

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.CoverArtNotFound);
    }

    [Fact]
    public async Task GetCoverArtUrlAsync_ShouldReturnUrl_WhenFound()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);
        var releaseId = "123e4567-e89b-12d3-a456-426614174000";

        // Act
        var result = await client.GetCoverArtUrlAsync(releaseId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain(releaseId);
        result.Value.Should().Contain("front-500");
    }

    [Fact]
    public async Task DownloadCoverArtAsync_ShouldReturnImageData()
    {
        // Arrange
        var expectedData = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }; // JPEG header
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, expectedData);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);

        // Act
        var result = await client.DownloadCoverArtAsync("https://coverartarchive.org/release/123/front-500");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(expectedData);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldSupportCancellation()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK);
        var httpClient = new HttpClient(handler);
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();
        var client = new MusicBrainzClient(httpClient, logger);
        
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act
        Func<Task> act = async () => await client.LookupDiscAsync("test-disc-id", cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void Constructor_ShouldRequireHttpClient()
    {
        // Arrange
        var logger = Substitute.For<ILogger<MusicBrainzClient>>();

        // Act
        Action act = () => new MusicBrainzClient(null!, logger);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("httpClient");
    }

    [Fact]
    public void Constructor_ShouldRequireLogger()
    {
        // Arrange
        var httpClient = new HttpClient();

        // Act
        Action act = () => new MusicBrainzClient(httpClient, null!);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithParameterName("logger");
    }
}

/// <summary>
/// Fake HTTP message handler for testing.
/// </summary>
internal class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly HttpStatusCode _statusCode;
    private readonly byte[]? _content;
    private int _requestCount;

    public Uri? LastRequestUri { get; private set; }

    public int RequestCount => Volatile.Read(ref _requestCount);

    public FakeHttpMessageHandler(
        HttpStatusCode statusCode = HttpStatusCode.OK,
        byte[]? content = null)
    {
        _statusCode = statusCode;
        _content = content;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);
        LastRequestUri = request.RequestUri;

        var response = new HttpResponseMessage(_statusCode);

        if (_content != null)
        {
            response.Content = new ByteArrayContent(_content);
        }
        else
        {
            // Return empty JSON for successful responses
            response.Content = new StringContent("{}");
        }

        return Task.FromResult(response);
    }
}
