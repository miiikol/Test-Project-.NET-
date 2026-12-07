using Maintenance.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Maintenance.Api.Infrastructure;

/// <summary>
/// 就绪检查：验证数据库是否可连接，供容器编排与负载均衡判断是否接收流量。
/// </summary>
public sealed class DatabaseHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("数据库连接正常。")
                : HealthCheckResult.Unhealthy("数据库无法连接。");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("数据库连接检查失败。", ex);
        }
    }
}
