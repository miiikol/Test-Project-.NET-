using Maintenance.Api.Models;

namespace Maintenance.Api.SharePoint;

public sealed record TicketArchiveDocument(
    Ticket Ticket,
    string ClosedBy,
    DateTimeOffset ClosedAt,
    int FileCount);

/// <summary>
/// 归档文档渲染：HTML 记录与 PDF 记录。替换实现即可切换排版或模板。
/// </summary>
public interface IArchiveDocumentRenderer
{
    string RenderHtml(TicketArchiveDocument document);

    byte[] RenderPdf(TicketArchiveDocument document);
}
