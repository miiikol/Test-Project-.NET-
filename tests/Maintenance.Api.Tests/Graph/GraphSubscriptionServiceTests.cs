using System.Net;
using System.Text.Json;
using Maintenance.Api.Graph;
using Xunit;

namespace Maintenance.Api.Tests.Graph;

public sealed class GraphSubscriptionServiceTests
{
    private const string SubscriptionJson = """
        {
          "id": "sub-1",
          "resource": "users/sender@contoso.com/events",
          "expirationDateTime": "2027-01-01T00:00:00Z",
          "clientState": "state-123"
        }
        """;

    [Fact]
    public async Task EnsureSubscription_CreatesOnce_WithExpectedPayload()
    {
        var handler = new RecordingHandler().Enqueue(HttpStatusCode.Created, SubscriptionJson);
        using var http = CreateHttp(handler);
        var service = new GraphSubscriptionService(http, CreateOptions());

        var info = await service.EnsureSubscriptionAsync();

        Assert.NotNull(info);
        Assert.Equal("sub-1", info!.Id);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://graph.microsoft.com/v1.0/subscriptions", request.Uri);

        using var payload = JsonDocument.Parse(request.Body);
        var root = payload.RootElement;
        Assert.Equal("created,updated", root.GetProperty("changeType").GetString());
        Assert.Equal("https://example.test/api/graph/webhook", root.GetProperty("notificationUrl").GetString());
        Assert.Equal("users/sender@contoso.com/events", root.GetProperty("resource").GetString());
        Assert.Equal("state-123", root.GetProperty("clientState").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("expirationDateTime").GetString()));

        // 第二次调用命中进程内缓存，不再请求 Graph。
        var again = await service.EnsureSubscriptionAsync();
        Assert.Equal("sub-1", again!.Id);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task RenewSubscription_SendsPatchWithNewExpiration()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.Created, SubscriptionJson)
            .Enqueue(HttpStatusCode.OK, SubscriptionJson);
        using var http = CreateHttp(handler);
        var service = new GraphSubscriptionService(http, CreateOptions());

        await service.EnsureSubscriptionAsync();
        var renewed = await service.RenewSubscriptionAsync("sub-1");

        Assert.Equal("sub-1", renewed!.Id);
        Assert.Equal(2, handler.Requests.Count);

        var patch = handler.Requests[1];
        Assert.Equal(HttpMethod.Patch, patch.Method);
        Assert.Equal("https://graph.microsoft.com/v1.0/subscriptions/sub-1", patch.Uri);

        using var payload = JsonDocument.Parse(patch.Body);
        Assert.False(string.IsNullOrWhiteSpace(
            payload.RootElement.GetProperty("expirationDateTime").GetString()));
    }

    [Fact]
    public async Task EnsureSubscription_ThrowsWhenLimitReached()
    {
        var handler = new RecordingHandler();
        using var http = CreateHttp(handler);
        var service = new GraphSubscriptionService(http, CreateOptions(maxSubscriptions: 0));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EnsureSubscriptionAsync());
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task EnsureSubscription_RequiresWebhookConfiguration()
    {
        var handler = new RecordingHandler();
        using var http = CreateHttp(handler);
        var options = CreateOptions();
        options.WebhookClientState = string.Empty;
        var service = new GraphSubscriptionService(http, options);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.EnsureSubscriptionAsync());
        Assert.Empty(handler.Requests);
    }

    private static HttpClient CreateHttp(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("https://graph.microsoft.com/v1.0/") };

    private static GraphOptions CreateOptions(int maxSubscriptions = 1) => new()
    {
        Enabled = true,
        TenantId = "tenant-id",
        ClientId = "client-id",
        ClientSecret = "client-secret",
        MailSenderUserId = "sender@contoso.com",
        MailRecipient = "ops@contoso.com",
        WebhookUrl = "https://example.test/api/graph/webhook",
        WebhookClientState = "state-123",
        MaxSubscriptions = maxSubscriptions,
        SubscriptionMinutes = 60,
    };
}
