using Maintenance.Api.Models;

namespace Maintenance.Api.SharePoint;

/// <summary>
/// 工单关闭后的 SharePoint 归档。无租户或未启用时由 NoOp 实现兜底。
/// </summary>
public interface ISharePointArchiveService
{
    /// <summary>
    /// 归档已关闭工单；已归档时返回 null（幂等）。
    /// </summary>
    Task<TicketArchiveResult?> ArchiveClosedTicketAsync(
        Ticket ticket,
        string closedBy,
        DateTimeOffset closedAt,
        CancellationToken ct = default);
}
