using System.Net;
using Maintenance.Api.Tests.Infrastructure;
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
}
