using System.Net;
using System.Text;

namespace Maintenance.Api.SharePoint;

/// <summary>
/// 默认渲染器：HTML 记录 + 单页 PDF 记录。
/// PDF 使用内置 Helvetica 生成最小合法文件，仅支持 ASCII，中文会被替换为 ?；
/// 真实中文 PDF 需要嵌入 Unicode 字体（如 Noto Sans SC）或引入第三方 PDF 库，属于待租户/后续增强项。
/// </summary>
public sealed class SimpleArchiveDocumentRenderer : IArchiveDocumentRenderer
{
    public string RenderHtml(TicketArchiveDocument document)
    {
        var ticket = document.Ticket;
        return $$"""
        <!DOCTYPE html>
        <html lang="zh-CN">
        <head>
          <meta charset="utf-8">
          <title>工单 #{{ticket.Id}} 归档</title>
        </head>
        <body>
          <h1>工单 #{{ticket.Id}} {{WebUtility.HtmlEncode(ticket.Title)}}</h1>
          <dl>
            <dt>设备</dt><dd>{{WebUtility.HtmlEncode(ticket.Device)}}</dd>
            <dt>状态</dt><dd>{{ticket.Status}}</dd>
            <dt>创建时间</dt><dd>{{ticket.CreatedAt:yyyy-MM-dd HH:mm:ss}} UTC</dd>
            <dt>关闭人</dt><dd>{{WebUtility.HtmlEncode(document.ClosedBy)}}</dd>
            <dt>关闭时间</dt><dd>{{document.ClosedAt:yyyy-MM-dd HH:mm:ss}} UTC</dd>
            <dt>归档文件数</dt><dd>{{document.FileCount}}</dd>
          </dl>
        </body>
        </html>
        """;
    }

    public byte[] RenderPdf(TicketArchiveDocument document)
    {
        var ticket = document.Ticket;
        var lines = new[]
        {
            $"Ticket #{ticket.Id}",
            $"Device: {ToAscii(ticket.Device)}",
            $"Status: {ticket.Status}",
            $"Created: {ticket.CreatedAt:yyyy-MM-dd HH:mm:ss} UTC",
            $"Closed by: {ToAscii(document.ClosedBy)}",
            $"Closed at: {document.ClosedAt:yyyy-MM-dd HH:mm:ss} UTC",
            $"Files: {document.FileCount}",
            "Note: non-ASCII text is shown as '?' (Unicode font pending)",
        };

        return SimplePdf.Create(lines);
    }

    private static string ToAscii(string value) =>
        new(value.Select(character => character <= 0x7F ? character : '?').ToArray());

    private static class SimplePdf
    {
        public static byte[] Create(IReadOnlyList<string> lines)
        {
            var content = new StringBuilder();
            content.Append("BT\n/F1 12 Tf\n50 800 Td\n");

            foreach (var line in lines)
            {
                content.Append('(').Append(Escape(line)).Append(") Tj\n0 -18 Td\n");
            }

            content.Append("ET\n");
            var stream = content.ToString();

            using var output = new MemoryStream();
            var offsets = new List<long>();

            void Write(string text)
            {
                var bytes = Encoding.ASCII.GetBytes(text);
                output.Write(bytes, 0, bytes.Length);
            }

            Write("%PDF-1.4\n");

            offsets.Add(output.Position);
            Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

            offsets.Add(output.Position);
            Write("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

            offsets.Add(output.Position);
            Write("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");

            offsets.Add(output.Position);
            Write("4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n");

            offsets.Add(output.Position);
            Write($"5 0 obj\n<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}endstream\nendobj\n");

            var xrefOffset = output.Position;
            Write("xref\n0 6\n0000000000 65535 f \n");

            foreach (var offset in offsets)
            {
                Write($"{offset:D10} 00000 n \n");
            }

            Write($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");

            return output.ToArray();
        }

        private static string Escape(string value) =>
            value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
    }
}
