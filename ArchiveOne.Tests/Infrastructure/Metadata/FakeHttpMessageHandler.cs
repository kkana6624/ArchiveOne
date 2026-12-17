using System.Net;
using System.Text;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Fake HTTP message handler that returns a fixed response (or runs a custom responder)
/// and records the requests it receives.
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;
    private int _requestCount;

    /// <summary>
    /// Returns <paramref name="content"/> as raw bytes, or an empty JSON object when it is null.
    /// </summary>
    public FakeHttpMessageHandler(
        HttpStatusCode statusCode = HttpStatusCode.OK,
        byte[]? content = null)
        : this(statusCode, content is null
            ? () => new StringContent("{}")
            : () => new ByteArrayContent(content))
    {
    }

    /// <summary>
    /// Returns <paramref name="jsonContent"/> as an application/json response.
    /// </summary>
    public FakeHttpMessageHandler(HttpStatusCode statusCode, string jsonContent)
        : this(statusCode, () => new StringContent(jsonContent, Encoding.UTF8, "application/json"))
    {
    }

    /// <summary>
    /// Delegates each request to <paramref name="respond"/>, which may throw or delay
    /// to simulate network failures and timeouts.
    /// </summary>
    public FakeHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    {
        _respond = respond;
    }

    private FakeHttpMessageHandler(HttpStatusCode statusCode, Func<HttpContent> createContent)
        : this((_, _) => Task.FromResult(new HttpResponseMessage(statusCode) { Content = createContent() }))
    {
    }

    /// <summary>
    /// Creates a handler whose requests fail with <paramref name="exception"/>.
    /// </summary>
    public static FakeHttpMessageHandler Throwing(Exception exception) =>
        new((_, _) => Task.FromException<HttpResponseMessage>(exception));

    /// <summary>
    /// Creates a handler whose requests never complete until they are cancelled,
    /// so that HttpClient.Timeout (or the caller's token) ends them.
    /// </summary>
    public static FakeHttpMessageHandler Hanging() =>
        new(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable: the delay only ends by cancellation.");
        });

    public Uri? LastRequestUri { get; private set; }

    public HttpMethod? LastRequestMethod { get; private set; }

    public string? LastUserAgent { get; private set; }

    public int RequestCount => Volatile.Read(ref _requestCount);

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);
        LastRequestUri = request.RequestUri;
        LastRequestMethod = request.Method;
        LastUserAgent = request.Headers.UserAgent.ToString();

        return _respond(request, cancellationToken);
    }
}
