using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ArchiveOne.Application.DTOs;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using ArchiveOne.Infrastructure.Metadata;
using ArchiveOne.Tests.Domain.Services;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests for AccurateRipClient (ADR 003 sections 1.5 and 1.7, decision 1).
/// Every test uses a fake handler: no test reaches accuraterip.com.
/// </summary>
public sealed class AccurateRipClientTests
{
    private static readonly TimeSpan ShortHttpTimeout = TimeSpan.FromMilliseconds(100);

    // Real-time upper bound used only to fail fast if a request never completes.
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    private static readonly AccurateRipDiscId SampleId = new(10, 0x00164419u, 0x00b9f6e2u, 0x9e11600bu);

    private static readonly AccurateRipClientOptions EnabledOptions = new() { Enabled = true };

    private static AccurateRipClient CreateClient(
        HttpClient httpClient,
        AccurateRipClientOptions? options = null,
        TimeProvider? timeProvider = null) =>
        new(httpClient, options ?? EnabledOptions, Substitute.For<ILogger<AccurateRipClient>>(), timeProvider);

    private static byte[] SampleResponseBytes() => AccurateRipTestData.Response(
        AccurateRipTestData.Chunk(2, 0x00164419u, 0x00b9f6e2u, 0x9e11600bu,
            (5, 0x11223344u, 0xaabbccddu),
            (200, 0x55667788u, 0u)));

    [Fact]
    public void Options_ShouldBeDisabledByDefault()
    {
        var options = new AccurateRipClientOptions();

        options.Enabled.Should().BeFalse();
        options.BaseAddress.Should().Be(new Uri("https://www.accuraterip.com/"));
    }

    [Fact]
    public async Task LookupAsync_ShouldReturnDisabledWithoutHttpCall_WhenDisabled()
    {
        var handler = new FakeHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("No HTTP request may be sent while the lookup is disabled."));
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, new AccurateRipClientOptions());

        var result = await client.LookupAsync(SampleId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be(AccurateRipLookupStatus.Disabled);
        result.Value.Response.Should().BeNull();
        handler.RequestCount.Should().Be(0);
    }

    [Fact]
    public async Task LookupAsync_ShouldRequestExactDatabasePath()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, SampleResponseBytes());
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        await client.LookupAsync(SampleId, CancellationToken.None);

        handler.LastRequestMethod.Should().Be(HttpMethod.Get);
        handler.LastRequestUri!.AbsoluteUri.Should().Be(
            "https://www.accuraterip.com/accuraterip/9/1/4/dBAR-010-00164419-00b9f6e2-9e11600b.bin");
    }

    [Fact]
    public async Task LookupAsync_ShouldUseConfiguredBaseAddress()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, SampleResponseBytes());
        using var httpClient = new HttpClient(handler);
        var options = new AccurateRipClientOptions { Enabled = true, BaseAddress = new Uri("http://localhost:8080/mirror") };
        var client = CreateClient(httpClient, options);

        await client.LookupAsync(SampleId, CancellationToken.None);

        handler.LastRequestUri!.AbsoluteUri.Should().Be(
            "http://localhost:8080/mirror/accuraterip/9/1/4/dBAR-010-00164419-00b9f6e2-9e11600b.bin");
    }

    [Fact]
    public async Task LookupAsync_ShouldNotOverwriteConfiguredUserAgent()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, SampleResponseBytes());
        using var httpClient = new HttpClient(handler);
        httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ArchiveOne-Tests/1.0");
        var client = CreateClient(httpClient);

        await client.LookupAsync(SampleId, CancellationToken.None);

        handler.LastUserAgent.Should().Be("ArchiveOne-Tests/1.0");
    }

    [Fact]
    public async Task LookupAsync_ShouldReturnParsedResponse_WhenFound()
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, SampleResponseBytes()));
        var client = CreateClient(httpClient);

        var result = await client.LookupAsync(SampleId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be(AccurateRipLookupStatus.Found);
        var chunk = result.Value.Response!.Chunks.Should().ContainSingle().Subject;
        chunk.TrackCount.Should().Be(2);
        chunk.Id1.Should().Be(0x00164419u);
        chunk.Id2.Should().Be(0x00b9f6e2u);
        chunk.CddbId.Should().Be(0x9e11600bu);
        chunk.Tracks.Should().Equal(
            new AccurateRipTrackEntry(5, 0x11223344u, 0xaabbccddu),
            new AccurateRipTrackEntry(200, 0x55667788u, 0u));
    }

    [Fact]
    public async Task LookupAsync_ShouldReturnNotInDatabase_When404()
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.NotFound));
        var client = CreateClient(httpClient);

        var result = await client.LookupAsync(SampleId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be(AccurateRipLookupStatus.NotInDatabase);
        result.Value.Response.Should().BeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task LookupAsync_ShouldReturnServiceError_WhenOtherNonSuccessStatus(HttpStatusCode statusCode)
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(statusCode));
        var client = CreateClient(httpClient);

        var result = await client.LookupAsync(SampleId, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.AccurateRipServiceError);
        result.Error.Value.Message.Should().Contain(((int)statusCode).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task LookupAsync_ShouldReturnInvalidResponse_WhenBodyIsMalformed()
    {
        var truncated = SampleResponseBytes()[..20];
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, truncated));
        var client = CreateClient(httpClient);

        var result = await client.LookupAsync(SampleId, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.AccurateRipInvalidResponse);
    }

    [Fact]
    public async Task LookupAsync_ShouldReturnInvalidResponse_WhenBodyIsEmpty()
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, Array.Empty<byte>()));
        var client = CreateClient(httpClient);

        var result = await client.LookupAsync(SampleId, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.AccurateRipInvalidResponse);
    }

    [Fact]
    public async Task LookupAsync_ShouldReturnNetworkError_WhenHttpRequestFails()
    {
        using var httpClient = new HttpClient(
            FakeHttpMessageHandler.Throwing(new HttpRequestException("No such host")));
        var client = CreateClient(httpClient);

        var result = await client.LookupAsync(SampleId, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.NetworkError);
    }

    [Fact]
    public async Task LookupAsync_ShouldReturnNetworkError_WhenRequestTimesOut()
    {
        using var httpClient = new HttpClient(FakeHttpMessageHandler.Hanging()) { Timeout = ShortHttpTimeout };
        var client = CreateClient(httpClient);

        var result = await client.LookupAsync(SampleId, CancellationToken.None).WaitAsync(TestTimeout);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.NetworkError);
        result.Error.Value.Message.Should().Contain("timed out");
    }

    [Fact]
    public async Task LookupAsync_ShouldThrow_WhenCallerCancelsDuringRequest()
    {
        using var httpClient = new HttpClient(FakeHttpMessageHandler.Hanging());
        var client = CreateClient(httpClient);
        using var cts = new CancellationTokenSource(ShortHttpTimeout);

        Func<Task> act = () => client.LookupAsync(SampleId, cts.Token).WaitAsync(TestTimeout);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task LookupAsync_ShouldReturnUnknownError_WhenUnexpectedExceptionOccurs()
    {
        using var httpClient = new HttpClient(
            FakeHttpMessageHandler.Throwing(new InvalidOperationException("boom")));
        var client = CreateClient(httpClient);

        var result = await client.LookupAsync(SampleId, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.UnknownError);
        result.Error.Value.Message.Should().Contain("boom");
    }

    [Fact]
    public async Task LookupAsync_ShouldNotDelay_WhenFirstRequest()
    {
        var timeProvider = new FakeTimeProvider();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.NotFound);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, timeProvider: timeProvider);

        // Fake time is never advanced, so any rate limit delay would never complete.
        var result = await client.LookupAsync(SampleId, CancellationToken.None).WaitAsync(TestTimeout);

        result.IsSuccess.Should().BeTrue();
        handler.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task LookupAsync_ShouldDelaySecondRequest_UntilHalfASecondHasElapsed()
    {
        var timeProvider = new FakeTimeProvider();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.NotFound);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, timeProvider: timeProvider);

        await client.LookupAsync(SampleId, CancellationToken.None).WaitAsync(TestTimeout);

        // The uncontended semaphore is acquired synchronously, so the delay timer is
        // registered with the fake time provider before LookupAsync returns.
        var secondRequest = client.LookupAsync(SampleId, CancellationToken.None);
        var countBeforeAdvance = handler.RequestCount;
        timeProvider.Advance(TimeSpan.FromMilliseconds(499));
        var completedBeforeInterval = secondRequest.IsCompleted;
        var countBeforeInterval = handler.RequestCount;
        timeProvider.Advance(TimeSpan.FromMilliseconds(1));
        var result = await secondRequest.WaitAsync(TestTimeout);

        countBeforeAdvance.Should().Be(1);
        completedBeforeInterval.Should().BeFalse();
        countBeforeInterval.Should().Be(1);
        result.IsSuccess.Should().BeTrue();
        handler.RequestCount.Should().Be(2);
    }

    [Fact]
    public async Task LookupAsync_ShouldNotDelay_WhenIntervalHasAlreadyElapsed()
    {
        var timeProvider = new FakeTimeProvider();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.NotFound);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, timeProvider: timeProvider);

        await client.LookupAsync(SampleId, CancellationToken.None).WaitAsync(TestTimeout);
        timeProvider.Advance(TimeSpan.FromMilliseconds(500));

        // Fake time is not advanced any further, so a delay would never complete.
        var result = await client.LookupAsync(SampleId, CancellationToken.None).WaitAsync(TestTimeout);

        result.IsSuccess.Should().BeTrue();
        handler.RequestCount.Should().Be(2);
    }

    [Fact]
    public async Task LookupAsync_ShouldThrow_WhenCallerCancelsDuringRateLimitDelay()
    {
        var timeProvider = new FakeTimeProvider();
        var handler = new FakeHttpMessageHandler(HttpStatusCode.NotFound);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, timeProvider: timeProvider);
        await client.LookupAsync(SampleId, CancellationToken.None).WaitAsync(TestTimeout);
        using var cts = new CancellationTokenSource();

        var secondRequest = client.LookupAsync(SampleId, cts.Token);
        await cts.CancelAsync();
        Func<Task> act = () => secondRequest.WaitAsync(TestTimeout);

        await act.Should().ThrowAsync<OperationCanceledException>();
        handler.RequestCount.Should().Be(1);
    }
}
