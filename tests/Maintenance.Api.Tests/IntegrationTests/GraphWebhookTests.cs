using System.Net;
using System.Text;
using System.Text.Json;
using Maintenance.Api.Graph;
using Maintenance.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Maintenance.Api.Tests.IntegrationTests;

public sealed class GraphWebhookTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task ValidationToken_IsEchoedAsPlainText()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/graph/webhook?validationToken=abc%20123", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("abc 123", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MissingToken_ReturnsAccepted()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/graph/webhook", content: null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task Notification_WithInvalidClientState_IsRejected()
    {
        using var secureFactory = new SecureWebhookFactory();
        using var client = secureFactory.CreateClient();

        var response = await client.PostAsync(
            "/api/graph/webhook",
            JsonContent("wrong-state"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Notification_WithMatchingClientState_ReturnsAccepted()
    {
        using var secureFactory = new SecureWebhookFactory();
        using var client = secureFactory.CreateClient();

        var response = await client.PostAsync(
            "/api/graph/webhook",
            JsonContent("expected-state"));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task Notification_WithoutConfiguredClientState_IsRejected()
    {
        // Graph 未配置校验串时必须 fail-closed，不能接受无法校验来源的通知。
        using var client = factory.CreateClient();

        var response = await client.PostAsync(
            "/api/graph/webhook",
            JsonContent("anything"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task MalformedJson_ReturnsBadRequest()
    {
        using var secureFactory = new SecureWebhookFactory();
        using var client = secureFactory.CreateClient();

        using var content = new StringContent("{not-json", Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/graph/webhook", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DuplicateNotification_IsHandledOnce()
    {
        using var recordingFactory = new RecordingWebhookFactory();
        using var client = recordingFactory.CreateClient();

        var response = await client.PostAsync(
            "/api/graph/webhook",
            NotificationsContent("expected-state", ("event-1", "event-1"), ("event-1", "event-1")));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(1, recordingFactory.Handler.Calls);
    }

    [Fact]
    public async Task Notifications_WithDifferentResourceDataIds_AreAllHandled()
    {
        // 同一 resource 下的不同事件必须分别处理，不能被粗粒度 key 误判为重复。
        using var recordingFactory = new RecordingWebhookFactory();
        using var client = recordingFactory.CreateClient();

        var response = await client.PostAsync(
            "/api/graph/webhook",
            NotificationsContent("expected-state", ("event-a", "event-a"), (null, "event-b")));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(2, recordingFactory.Handler.Calls);
    }

    private static StringContent JsonContent(string clientState) =>
        new(
            $$"""
            {
              "value": [
                {
                  "subscriptionId": "sub-1",
                  "clientState": "{{clientState}}",
                  "changeType": "created",
                  "resource": "users/sender@contoso.com/events"
                }
              ]
            }
            """,
            Encoding.UTF8,
            "application/json");

    private static StringContent NotificationsContent(
        string clientState,
        params (string? Id, string? ResourceDataId)[] events)
    {
        var notifications = events.Select(item =>
        {
            var idProperty = item.Id is null ? string.Empty : $"\"id\": \"{item.Id}\",";
            var resourceData = item.ResourceDataId is null
                ? string.Empty
                : $"\"resourceData\": {{ \"id\": \"{item.ResourceDataId}\" }},";

            return $$"""
                {
                  "subscriptionId": "sub-1",
                  "clientState": "{{clientState}}",
                  "changeType": "updated",
                  "resource": "users/sender@contoso.com/events",
                  {{idProperty}}
                  {{resourceData}}
                  "tenantId": "tenant-id"
                }
                """;
        });

        return new StringContent(
            $$"""{ "value": [ {{string.Join(",", notifications)}} ] }""",
            Encoding.UTF8,
            "application/json");
    }

    private class SecureWebhookFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Graph:WebhookClientState"] = "expected-state",
                }));
        }
    }

    private sealed class RecordingWebhookFactory : SecureWebhookFactory
    {
        public RecordingHandler Handler { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IGraphChangeNotificationHandler>();
                services.AddSingleton<IGraphChangeNotificationHandler>(Handler);
            });
        }
    }

    private sealed class RecordingHandler : IGraphChangeNotificationHandler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public Task HandleAsync(JsonElement notification, CancellationToken ct = default)
        {
            Interlocked.Increment(ref _calls);
            return Task.CompletedTask;
        }
    }
}
