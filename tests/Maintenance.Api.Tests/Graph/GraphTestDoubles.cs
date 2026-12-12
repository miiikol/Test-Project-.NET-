using System.Net;
using System.Text;
using Azure.Core;
using Maintenance.Api.Graph;
using Microsoft.Graph;

namespace Maintenance.Api.Tests.Graph;

/// <summary>记录每次请求的方法 / URL / Body / 关键头，供断言使用。</summary>
internal sealed record RecordedRequest(
    HttpMethod Method,
    string Uri,
    string Body,
    string? ContentType = null,
    string? ContentRange = null);

/// <summary>按预设队列返回响应，并记录收到的请求；无需真实网络。</summary>
internal sealed class RecordingHandler : HttpMessageHandler
{
    private readonly Queue<HttpResponseMessage> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public RecordingHandler Enqueue(HttpStatusCode statusCode, string? json = null)
    {
        var response = new HttpResponseMessage(statusCode);
        if (json is not null)
        {
            response.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        _responses.Enqueue(response);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken);

        Requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri!.ToString(),
            body,
            request.Content?.Headers.ContentType?.MediaType,
            request.Content?.Headers.ContentRange?.ToString()));

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException("RecordingHandler 没有预置响应。");
        }

        return _responses.Dequeue();
    }
}

/// <summary>固定返回同一个令牌，避免测试依赖 Azure.Identity 与真实租户。</summary>
internal sealed class FakeTokenCredential : TokenCredential
{
    private static readonly AccessToken Token = new("fake-token", DateTimeOffset.MaxValue);

    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        Token;

    public override ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(Token);
}

internal static class GraphTestFactory
{
    public static GraphServiceClient CreateClient(RecordingHandler handler) =>
        new(new HttpClient(handler), new FakeTokenCredential(), ["https://graph.microsoft.com/.default"]);

    public static GraphOptions CreateOptions() => new()
    {
        Enabled = true,
        TenantId = "tenant-id",
        ClientId = "client-id",
        ClientSecret = "client-secret",
        MailSenderUserId = "sender@contoso.com",
        MailRecipient = "ops@contoso.com",
        CalendarUserId = "calendar@contoso.com",
    };
}
