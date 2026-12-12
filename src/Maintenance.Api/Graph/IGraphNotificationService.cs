using Maintenance.Api.Models;

namespace Maintenance.Api.Graph;

/// <summary>
/// 工单事件的 Microsoft Graph 通知。无租户或未启用 Graph 时由 NoOp 实现兜底。
/// </summary>
public interface IGraphNotificationService
{
    Task NotifyTicketCreatedAsync(Ticket ticket, CancellationToken ct = default);
}
