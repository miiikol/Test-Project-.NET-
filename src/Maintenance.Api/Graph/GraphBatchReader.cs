using System.Net.Http.Json;
using System.Text.Json;

namespace Maintenance.Api.Graph;

public sealed record GraphBatchRequest(string Id, string Method, string Url);

public sealed record GraphBatchResponse(string Id, int Status, JsonElement Body);

/// <summary>
/// Graph $batch 最小封装：一次 POST /$batch 批量读取多个资源。
/// 依赖已配置 BaseAddress 与认证的 HttpClient。
/// </summary>
public sealed class GraphBatchReader(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<GraphBatchResponse>> SendAsync(
        IReadOnlyList<GraphBatchRequest> requests,
        CancellationToken ct = default)
    {
        using var content = JsonContent.Create(new { requests }, options: JsonOptions);
        using var response = await http.PostAsync("$batch", content, ct);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(ct);
        using var document = JsonDocument.Parse(payload);

        var results = new List<GraphBatchResponse>();
        if (!document.RootElement.TryGetProperty("responses", out var responses))
        {
            return results;
        }

        foreach (var item in responses.EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idElement) ? idElement.GetString() ?? string.Empty : string.Empty;
            var status = item.TryGetProperty("status", out var statusElement) ? statusElement.GetInt32() : 0;
            var body = item.TryGetProperty("body", out var bodyElement)
                ? bodyElement.Clone()
                : default;

            results.Add(new GraphBatchResponse(id, status, body));
        }

        return results;
    }
}
