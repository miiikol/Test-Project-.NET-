using Maintenance.Api.Models;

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

public sealed class NoOpTicketAttachmentProvider : ITicketAttachmentProvider
{
    public Task<IReadOnlyList<TicketAttachment>> GetAttachmentsAsync(
        Ticket ticket,
        CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TicketAttachment>>([]);
}
