using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;

namespace Maintenance.Api.Graph;

/// <summary>
/// 基于原始 Graph REST 的订阅服务：创建 /subscriptions，续订 PATCH /subscriptions/{id}。
/// 订阅仅保存在进程内，重启后重新创建；生产多实例部署应改为持久化。
/// </summary>
public sealed class GraphSubscriptionService(HttpClient http, GraphOptions options) : IGraphSubscriptionService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan RenewWindow = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, GraphSubscriptionInfo> _subscriptions =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task<GraphSubscriptionInfo?> EnsureSubscriptionAsync(CancellationToken ct = default)
    {
        EnsureConfigured();

        var resource = options.EventSubscriptionResource;
        await _lock.WaitAsync(ct);
        try
        {
            if (_subscriptions.TryGetValue(resource, out var existing))
            {
                // 距离到期不足 10 分钟时主动续订，避免通知中断。
                return DateTimeOffset.UtcNow + RenewWindow < existing.Expiration
                    ? existing
                    : await RenewCoreAsync(existing.Id, ct);
            }

            if (_subscriptions.Count >= options.MaxSubscriptions)
            {
                throw new InvalidOperationException(
                    $"Graph 订阅数量已达上限 {options.MaxSubscriptions}，拒绝继续创建。");
            }

            return await CreateAsync(resource, ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<GraphSubscriptionInfo?> RenewSubscriptionAsync(
        string subscriptionId,
        CancellationToken ct = default)
    {
        EnsureConfigured();

        await _lock.WaitAsync(ct);
        try
        {
            return await RenewCoreAsync(subscriptionId, ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<GraphSubscriptionInfo> CreateAsync(string resource, CancellationToken ct)
    {
        var expiration = DateTimeOffset.UtcNow.AddMinutes(options.SubscriptionMinutes);
        var payload = new Dictionary<string, object?>
        {
            ["changeType"] = string.Join(',', options.SubscriptionChangeTypes),
            ["notificationUrl"] = options.WebhookUrl,
            ["resource"] = resource,
            ["expirationDateTime"] = expiration,
            ["clientState"] = options.WebhookClientState,
            ["lifecycleNotificationUrl"] = options.WebhookUrl,
        };

        using var content = JsonContent.Create(payload, options: JsonOptions);
        using var response = await http.PostAsync("subscriptions", content, ct);
        response.EnsureSuccessStatusCode();

        var info = await ParseAsync(response, resource, ct);
        _subscriptions[resource] = info;
        return info;
    }

    private async Task<GraphSubscriptionInfo> RenewCoreAsync(string subscriptionId, CancellationToken ct)
    {
        var expiration = DateTimeOffset.UtcNow.AddMinutes(options.SubscriptionMinutes);
        using var content = JsonContent.Create(
            new Dictionary<string, object?> { ["expirationDateTime"] = expiration },
            options: JsonOptions);

        using var request = new HttpRequestMessage(HttpMethod.Patch, $"subscriptions/{subscriptionId}")
        {
            Content = content,
        };

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var info = await ParseAsync(response, options.EventSubscriptionResource, ct);

        foreach (var key in _subscriptions
                     .Where(entry => string.Equals(entry.Value.Id, info.Id, StringComparison.OrdinalIgnoreCase))
                     .Select(entry => entry.Key)
                     .ToList())
        {
            _subscriptions[key] = info;
        }

        return info;
    }

    private async Task<GraphSubscriptionInfo> ParseAsync(
        HttpResponseMessage response,
        string fallbackResource,
        CancellationToken ct)
    {
        var payload = await response.Content.ReadAsStringAsync(ct);
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;

        var id = root.TryGetProperty("id", out var idElement)
            ? idElement.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(id))
        {
            throw new InvalidOperationException("Graph 订阅响应缺少 id。");
        }

        var resource = root.TryGetProperty("resource", out var resourceElement)
            ? resourceElement.GetString() ?? fallbackResource
            : fallbackResource;

        var expiration = DateTimeOffset.UtcNow.AddMinutes(options.SubscriptionMinutes);
        if (root.TryGetProperty("expirationDateTime", out var expirationElement)
            && DateTimeOffset.TryParse(expirationElement.GetString(), out var parsed))
        {
            expiration = parsed;
        }

        return new GraphSubscriptionInfo(id, resource, expiration, options.WebhookClientState);
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(options.WebhookUrl)
            || string.IsNullOrWhiteSpace(options.WebhookClientState)
            || string.IsNullOrWhiteSpace(options.MailSenderUserId))
        {
            throw new InvalidOperationException(
                "创建 Graph 订阅需要配置 WebhookUrl、WebhookClientState 与 MailSenderUserId。");
        }
    }
}
