using System.Net.Http.Headers;

namespace GraphDemo;

/// <summary>
/// 单次冒烟结果；非 2xx 也返回结果而不是抛异常，便于 CLI 汇总退出码。
/// </summary>
public sealed record GraphSmokeResult(string Name, bool Success, int StatusCode, string Body)
{
    public string Summary => $"{Name}: {(Success ? "OK" : "FAIL")} (HTTP {StatusCode})";
}

/// <summary>
/// 最小验证载体：对固定 Graph 端点发起带 Bearer 的 GET，并把非 2xx 映射为失败。
/// </summary>
public sealed class GraphSmokeClient(HttpClient http, IGraphTokenProvider tokenProvider)
{
    public Task<GraphSmokeResult> GetMeAsync(CancellationToken ct = default) =>
        GetAsync("me", "GET /me", ct);

    public Task<GraphSmokeResult> GetUsersAsync(int top = 5, CancellationToken ct = default) =>
        GetAsync($"users?$top={top}", "GET /users", ct);

    private async Task<GraphSmokeResult> GetAsync(string relativeUrl, string name, CancellationToken ct)
    {
        var token = await tokenProvider.GetAccessTokenAsync(ct);

        using var request = new HttpRequestMessage(HttpMethod.Get, relativeUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        return new GraphSmokeResult(name, response.IsSuccessStatusCode, (int)response.StatusCode, body);
    }
}
