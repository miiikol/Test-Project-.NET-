using Maintenance.Api.Models;
using Microsoft.Extensions.Logging;

namespace Maintenance.Api.SharePoint;

/// <summary>归档附件（来自工单附件存储；无租户时默认没有附件）。</summary>
public sealed record TicketAttachment(string FileName, string ContentType, byte[] Content);

/// <summary>
/// 工单附件来源。默认实现返回空集合，接入真实附件存储后替换注册即可。
/// </summary>
public interface ITicketAttachmentProvider
{
    Task<IReadOnlyList<TicketAttachment>> GetAttachmentsAsync(
        Ticket ticket,
        CancellationToken ct = default);
}

/// <summary>
/// 默认附件来源：没有附件存储时返回空集合，让归档流程仍可完成。
/// 记录 Debug 日志，避免「归档没有附件」被误认为附件丢失。
/// </summary>
public sealed class NoOpTicketAttachmentProvider(
    ILogger<NoOpTicketAttachmentProvider>? logger = null) : ITicketAttachmentProvider
{
    public Task<IReadOnlyList<TicketAttachment>> GetAttachmentsAsync(
        Ticket ticket,
        CancellationToken ct = default)
    {
        logger?.LogDebug(
            "工单 {TicketId} 使用 NoOp 附件来源，归档不包含附件（真实附件存储未接入）。",
            ticket.Id);

        return Task.FromResult<IReadOnlyList<TicketAttachment>>([]);
    }
}
