namespace Maintenance.Api.Graph;

/// <summary>Graph 未启用时的空实现。</summary>
public sealed class NoOpGraphSubscriptionService : IGraphSubscriptionService
{
    public Task<GraphSubscriptionInfo?> EnsureSubscriptionAsync(CancellationToken ct = default) =>
        Task.FromResult<GraphSubscriptionInfo?>(null);

    public Task<GraphSubscriptionInfo?> RenewSubscriptionAsync(
        string subscriptionId,
        CancellationToken ct = default) =>
        Task.FromResult<GraphSubscriptionInfo?>(null);
}
