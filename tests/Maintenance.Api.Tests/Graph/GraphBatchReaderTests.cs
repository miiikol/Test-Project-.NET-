using System.Net;
using System.Text.Json;
using Maintenance.Api.Graph;
using Xunit;

namespace Maintenance.Api.Tests.Graph;

public sealed class GraphBatchReaderTests
{
    [Fact]
    public async Task SendAsync_PostsBatchPayload_AndParsesResponses()
    {
        var handler = new RecordingHandler().Enqueue(HttpStatusCode.OK, """
            {
              "responses": [
                { "id": "1", "status": 200, "body": { "id": "u1", "displayName": "Alice" } },
                { "id": "2", "status": 404, "body": { "error": { "code": "Request_ResourceNotFound" } } }
              ]
            }
            """);

        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://graph.microsoft.com/v1.0/"),
        };

        var reader = new GraphBatchReader(http);
        var responses = await reader.SendAsync(new[]
        {
            new GraphBatchRequest("1", "GET", "/users?$select=id,displayName&$top=1"),
            new GraphBatchRequest("2", "GET", "/users/missing"),
        });

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://graph.microsoft.com/v1.0/$batch", request.Uri);

        using var payload = JsonDocument.Parse(request.Body);
        var requests = payload.RootElement.GetProperty("requests");
        Assert.Equal(2, requests.GetArrayLength());

        var first = requests[0];
        Assert.Equal("1", first.GetProperty("id").GetString());
        Assert.Equal("GET", first.GetProperty("method").GetString());
        Assert.Equal("/users?$select=id,displayName&$top=1", first.GetProperty("url").GetString());

        Assert.Equal(2, responses.Count);
        Assert.Equal("1", responses[0].Id);
        Assert.Equal(200, responses[0].Status);
        Assert.Equal("Alice", responses[0].Body.GetProperty("displayName").GetString());
        Assert.Equal(404, responses[1].Status);
    }
}
