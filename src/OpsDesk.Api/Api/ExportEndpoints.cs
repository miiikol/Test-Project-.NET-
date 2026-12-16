using System.Globalization;
using System.Text;
using OpsDesk.Api.Contracts;
using OpsDesk.Api.Data;
using OpsDesk.Api.Services;

namespace OpsDesk.Api.Api;

public static class ExportEndpoints
{
    /// <summary>CSV 首行表头（契约固定，Week21 PAD 直接按列名读取）。</summary>
    public const string CsvHeader = "ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired";

    public static void MapExportEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/exports/tickets.csv", async (
            HttpContext http,
            TicketService service,
            TicketStatus? status,
            TicketPriority? priority,
            string? department,
            CancellationToken ct) =>
        {
            var rows = await service.GetExportTicketsAsync(
                CurrentUser.GetUserId(http), status, priority, department, ct);
            var fileName = $"opsdesk-tickets-{DateTime.UtcNow:yyyyMMdd}.csv";
            return Results.File(
                BuildCsv(rows),
                "text/csv; charset=utf-8",
                fileName);
        });
    }

    /// <summary>生成 UTF-8（带 BOM，便于 Excel/PAD 正确识别中文）CSV 字节。</summary>
    public static byte[] BuildCsv(IReadOnlyList<TicketExportRow> rows)
    {
        var sb = new StringBuilder();
        sb.Append(CsvHeader).Append("\r\n");
        foreach (var row in rows)
        {
            sb.Append(string.Join(",", new[]
            {
                row.TicketId.ToString(CultureInfo.InvariantCulture),
                Escape(row.Title),
                Escape(row.Device),
                Escape(row.Status),
                Escape(row.Priority),
                FormatUtc(row.CreatedAt),
                FormatUtc(row.ClosedAt),
                Escape(row.ClosedBy),
                Escape(row.Department),
                row.ApprovalRequired ? "true" : "false"
            })).Append("\r\n");
        }

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        return encoding.GetPreamble().Concat(encoding.GetBytes(sb.ToString())).ToArray();
    }

    private static string FormatUtc(DateTime? value) => value is null
        ? string.Empty
        : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
            .ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static string Escape(string value)
    {
        if (value.Length == 0)
        {
            return string.Empty;
        }

        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
