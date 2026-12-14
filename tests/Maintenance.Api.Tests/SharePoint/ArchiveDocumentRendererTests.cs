using System.Text;
using Maintenance.Api.Models;
using Maintenance.Api.SharePoint;
using Xunit;

namespace Maintenance.Api.Tests.SharePoint;

public sealed class ArchiveDocumentRendererTests
{
    private static readonly TicketArchiveDocument Document = new(
        new Ticket(
            42,
            "打印机卡纸",
            "HP-01",
            TicketStatuses.Closed,
            new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc)),
        "admin",
        new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero),
        FileCount: 3);

    [Fact]
    public void RenderHtml_ContainsTicketMetadataAndFileCount()
    {
        var html = new SimpleArchiveDocumentRenderer().RenderHtml(Document);

        Assert.Contains("工单 #42", html);
        Assert.Contains("打印机卡纸", html);
        Assert.Contains("HP-01", html);
        Assert.Contains("admin", html);
        Assert.Contains("归档文件数", html);
        Assert.Contains(">3<", html);
    }

    [Fact]
    public void RenderPdf_ProducesMinimalValidPdfWithAsciiMetadata()
    {
        var pdf = new SimpleArchiveDocumentRenderer().RenderPdf(Document);
        var text = Encoding.ASCII.GetString(pdf);

        Assert.StartsWith("%PDF-1.4", text);
        Assert.Contains("Ticket #42", text);
        Assert.Contains("Status: Closed", text);
        Assert.Contains("Files: 3", text);
        Assert.EndsWith("%%EOF\n", text);
    }
}
