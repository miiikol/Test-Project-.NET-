namespace Maintenance.Api.Graph;

/// <summary>
/// 启动时创建或续订 Graph 订阅；失败只记 Warning，不阻断 API 启动。
/// </summary>
public sealed class GraphSubscriptionHostedService(
    IGraphSubscriptionService subscriptions,
    ILogger<GraphSubscriptionHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var info = await subscriptions.EnsureSubscriptionAsync(stoppingToken);
            if (info is null)
            {
                logger.LogInformation("Graph 订阅未启用，跳过创建。");
                return;
            }

            logger.LogInformation(
                "Graph 订阅就绪：{SubscriptionId}，到期时间 {Expiration:u}。",
                info.Id,
                info.Expiration);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "创建或续订 Graph 订阅失败，变更通知可能不可用。");
        }
    }
}
