using System.Net;
using Xunit;

namespace GraphDemo.Tests;

public sealed class GraphSmokeRunnerTests
{
    [Theory]
    [InlineData(GraphDemoOptions.DelegatedMode, "https://graph.microsoft.com/v1.0/me")]
    [InlineData(GraphDemoOptions.ApplicationMode, "https://graph.microsoft.com/v1.0/users?$top=5")]
    public async Task Run_UsesModeSpecificEndpoint(string mode, string expectedUrl)
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK, """{"value":[]}""");
        using var http = TestHttp.Create(handler);
        var runner = new GraphSmokeRunner(
            new GraphSmokeClient(http, new FakeTokenProvider("token-abc")));

        var results = await runner.RunAsync(mode);

        var result = Assert.Single(results);
        Assert.True(result.Success);
        Assert.Equal(expectedUrl, handler.LastRequest!.RequestUri!.ToString());
    }
}
