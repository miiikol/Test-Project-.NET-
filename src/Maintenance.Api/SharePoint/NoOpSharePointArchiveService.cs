using Maintenance.Api.Models;

namespace Maintenance.Api.SharePoint;

/// <summary>SharePoint 未启用时的空实现：不发起任何网络请求。</summary>
public sealed class NoOpSharePointArchiveService(ILogger<NoOpSharePointArchiveService> logger)
    : ISharePointArchiveService
{
    public Task<TicketArchiveResult?> ArchiveClosedTicketAsync(
        Ticket ticket,
        string closedBy,
        DateTimeOffset closedAt,
        CancellationToken ct = default)
    {
        logger.LogDebug("SharePoint 归档未启用，跳过工单 {TicketId}。", ticket.Id);
        return Task.FromResult<TicketArchiveResult?>(null);
    }
}
