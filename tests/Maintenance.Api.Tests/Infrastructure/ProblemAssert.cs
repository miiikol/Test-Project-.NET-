using System.Text.Json;
using Xunit;

namespace Maintenance.Api.Tests.Infrastructure;

internal static class ProblemAssert
{
    public static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, int statusCode)
    {
        Assert.Equal(statusCode, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal(statusCode, root.GetProperty("status").GetInt32());
        Assert.True(root.TryGetProperty("traceId", out var traceId));
        Assert.False(string.IsNullOrWhiteSpace(traceId.GetString()));

        return root.Clone();
    }
}
