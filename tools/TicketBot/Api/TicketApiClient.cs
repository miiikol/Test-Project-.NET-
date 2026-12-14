using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TicketBot.Options;

namespace TicketBot.Api;

/// <summary>工单只读视图，字段与 Maintenance.Api 的 Ticket 契约一致。</summary>
public sealed record TicketSummary(int Id, string Title, string Device, string Status, DateTime CreatedAt);

public interface ITicketReader
{
    Task<TicketSummary?> GetTicketAsync(int id, CancellationToken ct = default);

    /// <summary>返回创建时间早于 staleAfter 且未关闭的工单。</summary>
    Task<IReadOnlyList<TicketSummary>> ListStaleAsync(TimeSpan staleAfter, CancellationToken ct = default);
}

public sealed class TicketApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// 以演示账号登录 Maintenance.Api，缓存 JWT 后查询工单。
/// 仅用于本地 Bot 演示；生产应改为托管身份或服务账号。
/// </summary>
public sealed class TicketApiClient : ITicketReader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly TicketBotOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private string? _token;
    private DateTimeOffset _tokenExpiresAt;

    public TicketApiClient(HttpClient http, IOptions<TicketBotOptions> options, TimeProvider timeProvider)
    {
        _http = http;
        _options = options.Value;
        _timeProvider = timeProvider;
        _http.BaseAddress = new Uri(_options.ApiBaseUrl.TrimEnd('/') + "/");
    }

    public async Task<TicketSummary?> GetTicketAsync(int id, CancellationToken ct = default)
    {
        await EnsureTokenAsync(ct);

        using var response = await _http.GetAsync($"api/tickets/{id}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<TicketSummary>(JsonOptions, ct);
    }

    public async Task<IReadOnlyList<TicketSummary>> ListStaleAsync(
        TimeSpan staleAfter,
        CancellationToken ct = default)
    {
        await EnsureTokenAsync(ct);

        // 只扫描未关闭状态，避免把 Closed 工单当成超时。
        var candidates = new List<TicketSummary>();
        foreach (var status in new[] { "Open", "InProgress" })
        {
            using var response = await _http.GetAsync(
                $"api/tickets?status={status}&page=1&pageSize=50",
                ct);
            await EnsureSuccessAsync(response);

            var page = await response.Content.ReadFromJsonAsync<PagedTickets>(JsonOptions, ct);
            if (page is not null)
            {
                candidates.AddRange(page.Items);
            }
        }

        var threshold = _timeProvider.GetUtcNow() - staleAfter;
        return candidates
            .Where(ticket => ticket.CreatedAt <= threshold.UtcDateTime)
            .GroupBy(ticket => ticket.Id)
            .Select(group => group.First())
            .OrderBy(ticket => ticket.CreatedAt)
            .ToList();
    }

    private async Task EnsureTokenAsync(CancellationToken ct)
    {
        if (_token is not null && _timeProvider.GetUtcNow() < _tokenExpiresAt - TimeSpan.FromMinutes(1))
        {
            return;
        }

        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_token is not null && _timeProvider.GetUtcNow() < _tokenExpiresAt - TimeSpan.FromMinutes(1))
            {
                return;
            }

            using var response = await _http.PostAsJsonAsync(
                "api/auth/login",
                new { username = _options.Username, password = _options.Password },
                ct);

            await EnsureSuccessAsync(response);

            var payload = await response.Content.ReadFromJsonAsync<LoginPayload>(JsonOptions, ct)
                          ?? throw new TicketApiException(500, "登录响应为空。");

            _token = payload.AccessToken;
            _tokenExpiresAt = payload.ExpiresAt;
            _http.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _token);
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync();
        throw new TicketApiException(
            (int)response.StatusCode,
            $"Maintenance.Api 返回 {(int)response.StatusCode}：{body}");
    }

    private sealed record LoginPayload(string AccessToken, DateTime ExpiresAt);

    private sealed record PagedTickets(IReadOnlyList<TicketSummary> Items, int Total);
}
