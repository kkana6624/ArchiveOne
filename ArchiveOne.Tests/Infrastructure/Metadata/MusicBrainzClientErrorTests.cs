using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ArchiveOne.Domain.Common;
using ArchiveOne.Infrastructure.Metadata;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Tests for how MusicBrainzClient maps HTTP, network, timeout, parsing and
/// cancellation failures to results.
/// </summary>
public class MusicBrainzClientErrorTests
{
    private static readonly TimeSpan ShortHttpTimeout = TimeSpan.FromMilliseconds(100);

    // Real-time upper bound used only to fail fast if a request never completes.
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    private static MusicBrainzClient CreateClient(HttpClient httpClient) =>
        new(httpClient, Substitute.For<ILogger<MusicBrainzClient>>());

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnServiceError_When400()
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.BadRequest, "invalid discid"));
        var client = CreateClient(httpClient);

        var result = await client.LookupDiscAsync("bad-disc-id");

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.MetadataServiceError);
        result.Error.Value.Message.Should().Contain("Invalid DiscID");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnServiceError_When503()
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.ServiceUnavailable));
        var client = CreateClient(httpClient);

        var result = await client.LookupDiscAsync("disc-id");

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.MetadataServiceError);
        result.Error.Value.Message.Should().Contain("ServiceUnavailable");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnNetworkError_WhenHttpRequestFails()
    {
        using var httpClient = new HttpClient(
            FakeHttpMessageHandler.Throwing(new HttpRequestException("No such host")));
        var client = CreateClient(httpClient);

        var result = await client.LookupDiscAsync("disc-id");

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.NetworkError);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnNetworkError_WhenRequestTimesOut()
    {
        using var httpClient = new HttpClient(FakeHttpMessageHandler.Hanging()) { Timeout = ShortHttpTimeout };
        var client = CreateClient(httpClient);

        var result = await client.LookupDiscAsync("disc-id").WaitAsync(TestTimeout);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.NetworkError);
        result.Error.Value.Message.Should().Contain("timed out");
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldThrow_WhenCallerCancelsDuringRequest()
    {
        using var httpClient = new HttpClient(FakeHttpMessageHandler.Hanging());
        var client = CreateClient(httpClient);
        using var cts = new CancellationTokenSource(ShortHttpTimeout);

        Func<Task> act = () => client.LookupDiscAsync("disc-id", cts.Token).WaitAsync(TestTimeout);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnServiceError_WhenJsonIsMalformed()
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, "{ \"releases\": [ { "));
        var client = CreateClient(httpClient);

        var result = await client.LookupDiscAsync("disc-id");

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.MetadataServiceError);
    }

    [Fact]
    public async Task LookupDiscAsync_ShouldReturnUnknownError_WhenUnexpectedExceptionOccurs()
    {
        using var httpClient = new HttpClient(
            FakeHttpMessageHandler.Throwing(new InvalidOperationException("boom")));
        var client = CreateClient(httpClient);

        var result = await client.LookupDiscAsync("disc-id");

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.UnknownError);
        result.Error.Value.Message.Should().Contain("boom");
    }

    [Fact]
    public async Task GetCoverArtUrlAsync_ShouldSendHeadRequest()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK);
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);

        await client.GetCoverArtUrlAsync("release-id");

        handler.LastRequestMethod.Should().Be(HttpMethod.Head);
        handler.LastRequestUri!.ToString().Should().Be("https://coverartarchive.org/release/release-id");
    }

    [Fact]
    public async Task GetCoverArtUrlAsync_ShouldReturnCoverArtError_WhenHttpRequestFails()
    {
        using var httpClient = new HttpClient(
            FakeHttpMessageHandler.Throwing(new HttpRequestException("No such host")));
        var client = CreateClient(httpClient);

        var result = await client.GetCoverArtUrlAsync("release-id");

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.CoverArtError);
    }

    [Fact]
    public async Task GetCoverArtUrlAsync_ShouldReturnCoverArtError_WhenRequestTimesOut()
    {
        using var httpClient = new HttpClient(FakeHttpMessageHandler.Hanging()) { Timeout = ShortHttpTimeout };
        var client = CreateClient(httpClient);

        var result = await client.GetCoverArtUrlAsync("release-id").WaitAsync(TestTimeout);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.CoverArtError);
        result.Error.Value.Message.Should().Contain("timed out");
    }

    [Fact]
    public async Task GetCoverArtUrlAsync_ShouldThrow_WhenCallerCancelsDuringRequest()
    {
        using var httpClient = new HttpClient(FakeHttpMessageHandler.Hanging());
        var client = CreateClient(httpClient);
        using var cts = new CancellationTokenSource(ShortHttpTimeout);

        Func<Task> act = () => client.GetCoverArtUrlAsync("release-id", cts.Token).WaitAsync(TestTimeout);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task DownloadCoverArtAsync_ShouldReturnDownloadError_WhenServerReturns404()
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.NotFound));
        var client = CreateClient(httpClient);

        var result = await client.DownloadCoverArtAsync("https://coverartarchive.org/release/id/front-500");

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.CoverArtDownloadError);
    }

    [Fact]
    public async Task DownloadCoverArtAsync_ShouldReturnDownloadError_WhenRequestTimesOut()
    {
        using var httpClient = new HttpClient(FakeHttpMessageHandler.Hanging()) { Timeout = ShortHttpTimeout };
        var client = CreateClient(httpClient);

        var result = await client
            .DownloadCoverArtAsync("https://coverartarchive.org/release/id/front-500")
            .WaitAsync(TestTimeout);

        result.IsFailure.Should().BeTrue();
        result.Error!.Value.Code.Should().Be(ErrorCodes.CoverArtDownloadError);
        result.Error.Value.Message.Should().Contain("timed out");
    }

    [Fact]
    public async Task DownloadCoverArtAsync_ShouldThrow_WhenCallerCancelsDuringRequest()
    {
        using var httpClient = new HttpClient(FakeHttpMessageHandler.Hanging());
        var client = CreateClient(httpClient);
        using var cts = new CancellationTokenSource(ShortHttpTimeout);

        Func<Task> act = () => client
            .DownloadCoverArtAsync("https://coverartarchive.org/release/id/front-500", cts.Token)
            .WaitAsync(TestTimeout);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
