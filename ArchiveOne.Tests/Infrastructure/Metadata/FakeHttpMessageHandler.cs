using System.Net;
using System.Text;

namespace ArchiveOne.Tests.Infrastructure.Metadata;

/// <summary>
/// Fake HTTP message handler that returns a fixed response and records the requests it receives.
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly HttpStatusCode _statusCode;
    private readonly Func<HttpContent> _createContent;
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

    private FakeHttpMessageHandler(HttpStatusCode statusCode, Func<HttpContent> createContent)
    {
        _statusCode = statusCode;
        _createContent = createContent;
    }

    public Uri? LastRequestUri { get; private set; }

    public int RequestCount => Volatile.Read(ref _requestCount);

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);
        LastRequestUri = request.RequestUri;

        var response = new HttpResponseMessage(_statusCode)
        {
            Content = _createContent()
        };

        return Task.FromResult(response);
    }
}
