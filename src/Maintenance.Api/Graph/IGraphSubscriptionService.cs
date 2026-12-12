namespace Maintenance.Api.Graph;

public sealed record GraphSubscriptionInfo(
    string Id,
    string Resource,
    DateTimeOffset Expiration,
    string ClientState);

/// <summary>
/// Graph 变更订阅的创建与续订。无租户时由 NoOp 实现兜底。
/// </summary>
public interface IGraphSubscriptionService
{
    Task<GraphSubscriptionInfo?> EnsureSubscriptionAsync(CancellationToken ct = default);

    Task<GraphSubscriptionInfo?> RenewSubscriptionAsync(string subscriptionId, CancellationToken ct = default);
}
