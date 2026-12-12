using Maintenance.Api.Models;

namespace Maintenance.Api.Graph;

/// <summary>
/// Graph:Enabled=false（默认）时的空实现：不发起任何网络请求，仅记录调试日志。
/// </summary>
public sealed class NoOpGraphNotificationService(ILogger<NoOpGraphNotificationService> logger) : IGraphNotificationService
{
    public Task NotifyTicketCreatedAsync(Ticket ticket, CancellationToken ct = default)
    {
        logger.LogDebug("Graph 通知未启用，跳过工单 {TicketId} 的邮件与日历通知。", ticket.Id);
        return Task.CompletedTask;
    }
}
