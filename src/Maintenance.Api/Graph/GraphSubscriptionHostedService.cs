using Microsoft.Extensions.Options;

namespace Maintenance.Api.Graph;

/// <summary>
/// 周期创建 / 续订 Graph 订阅：默认每 5 分钟检查一次，失败只记 Warning，下一轮继续重试。
/// </summary>
public sealed class GraphSubscriptionHostedService : BackgroundService
{
    private readonly IGraphSubscriptionService _subscriptions;
    private readonly ILogger<GraphSubscriptionHostedService> _logger;
    private readonly TimeSpan _interval;

    public GraphSubscriptionHostedService(
        IGraphSubscriptionService subscriptions,
        IOptions<GraphOptions> options,
        ILogger<GraphSubscriptionHostedService> logger,
        TimeSpan? interval = null)
    {
        _subscriptions = subscriptions;
        _logger = logger;
        _interval = interval ?? TimeSpan.FromMinutes(Math.Max(1, options.Value.SubscriptionRenewCheckMinutes));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RenewOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(_interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RenewOnceAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 正常停机。
        }
    }

    private async Task RenewOnceAsync(CancellationToken ct)
    {
        try
        {
            var info = await _subscriptions.EnsureSubscriptionAsync(ct);
            if (info is null)
            {
                _logger.LogInformation("Graph 订阅未启用，跳过创建。");
                return;
            }

            _logger.LogInformation(
                "Graph 订阅就绪：{SubscriptionId}，到期时间 {Expiration:u}。",
                info.Id,
                info.Expiration);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "创建或续订 Graph 订阅失败，下一轮将重试。");
        }
    }
}
