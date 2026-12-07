using System.Net;

namespace GraphDemo.Tests;

internal sealed class FakeTokenProvider(string token) : IGraphTokenProvider
{
    public Task<string> GetAccessTokenAsync(CancellationToken ct = default) =>
        Task.FromResult(token);
}

internal sealed class StubHttpMessageHandler(HttpStatusCode statusCode, string body) : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        LastRequest = request;

        return Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(body),
        });
    }
}

internal static class TestHttp
{
    public static HttpClient Create(StubHttpMessageHandler handler) =>
        new(handler)
        {
            BaseAddress = new Uri("https://graph.microsoft.com/v1.0/"),
        };
}
