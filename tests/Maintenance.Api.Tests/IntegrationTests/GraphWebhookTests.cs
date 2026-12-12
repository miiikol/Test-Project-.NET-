using System.Net;
using System.Text;
using Maintenance.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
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
    public async Task MalformedJson_ReturnsBadRequest()
    {
        using var client = factory.CreateClient();

        using var content = new StringContent("{not-json", Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/graph/webhook", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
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

    private sealed class SecureWebhookFactory : ApiFactory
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
}
