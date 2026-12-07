using System.Net;
using Xunit;

namespace GraphDemo.Tests;

public sealed class GraphSmokeClientTests
{
    [Fact]
    public async Task GetMe_SendsBearerTokenToMeEndpoint()
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK, """{"id":"user-1"}""");
        using var http = TestHttp.Create(handler);
        var client = new GraphSmokeClient(http, new FakeTokenProvider("token-abc"));

        var result = await client.GetMeAsync();

        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/me",
            handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.LastRequest.Headers.Authorization!.Scheme);
        Assert.Equal("token-abc", handler.LastRequest.Headers.Authorization!.Parameter);
    }

    [Fact]
    public async Task GetUsers_SendsTopQuery()
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK, """{"value":[]}""");
        using var http = TestHttp.Create(handler);
        var client = new GraphSmokeClient(http, new FakeTokenProvider("token-abc"));

        var result = await client.GetUsersAsync(top: 3);

        Assert.True(result.Success);
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/users?$top=3",
            handler.LastRequest!.RequestUri!.ToString());
    }

    [Fact]
    public async Task NonSuccessStatus_IsReportedAsFailure()
    {
        var handler = new StubHttpMessageHandler(
            HttpStatusCode.Forbidden,
            """{"error":{"code":"Forbidden"}}""");
        using var http = TestHttp.Create(handler);
        var client = new GraphSmokeClient(http, new FakeTokenProvider("token-abc"));

        var result = await client.GetUsersAsync();

        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
        Assert.Contains("Forbidden", result.Body);
    }
}
