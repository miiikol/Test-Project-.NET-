using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Maintenance.Api.Models;

namespace Maintenance.Api.SharePoint;

/// <summary>
/// 基于 Graph REST 的 SharePoint 归档：
/// 解析 site / drive / list → 上传 HTML 记录 → 写入列表行；已归档直接跳过。
/// </summary>
public sealed class GraphSharePointArchiveService(HttpClient http, SharePointOptions options)
    : ISharePointArchiveService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<TicketArchiveResult?> ArchiveClosedTicketAsync(
        Ticket ticket,
        string closedBy,
        DateTimeOffset closedAt,
        CancellationToken ct = default)
    {
        var site = await ResolveSiteAsync(ct);
        var drive = await ResolveDriveAsync(site.Id, ct);
        var list = await ResolveListAsync(site.Id, ct);

        // 幂等：列表里已存在同一 TicketId 时不再重复上传与写行。
        if (await IsArchivedAsync(site.Id, list.Id, ticket.Id, ct))
        {
            return null;
        }

        var html = RenderHtml(ticket, closedBy, closedAt);
        var fileName = $"ticket-{ticket.Id}.html";
        var folder = options.ArchiveFolder.Trim('/');
        var filePath = string.IsNullOrEmpty(folder) ? fileName : $"{folder}/{fileName}";

        var upload = await SharePointFileUploader.UploadAsync(
            http,
            drive.Id,
            filePath,
            Encoding.UTF8.GetBytes(html),
            options.SmallFileThresholdBytes,
            options.ChunkSizeBytes,
            ct);

        var metadata = new TicketArchiveMetadata(
            ticket.Id,
            ticket.Device,
            closedBy,
            closedAt,
            TicketStatuses.Closed,
            1,
            upload.WebUrl);

        var listItemId = await CreateListItemAsync(site.Id, list.Id, metadata, ct);
        return new TicketArchiveResult(listItemId, metadata);
    }

    private async Task<SharePointSite> ResolveSiteAsync(CancellationToken ct)
    {
        var url = string.IsNullOrWhiteSpace(options.SiteId)
            ? $"sites/{options.SiteHostname}:/{options.SitePath.Trim('/')}?$select=id,webUrl,displayName"
            : $"sites/{options.SiteId}?$select=id,webUrl,displayName";

        using var document = await GetJsonAsync(url, ct);
        var root = document.RootElement;

        return new SharePointSite(
            ReadRequiredString(root, "id"),
            ReadString(root, "webUrl"));
    }

    private async Task<SharePointDrive> ResolveDriveAsync(string siteId, CancellationToken ct)
    {
        using var document = await GetJsonAsync($"sites/{siteId}/drives?$select=id,name,webUrl", ct);

        var drives = ReadCollection(document.RootElement)
            .Select(element => new SharePointDrive(
                ReadRequiredString(element, "id"),
                ReadString(element, "name"),
                ReadString(element, "webUrl")))
            .ToList();

        if (drives.Count == 0)
        {
            throw new InvalidOperationException($"SharePoint 站点 {siteId} 没有可用的文档库。");
        }

        if (string.IsNullOrWhiteSpace(options.DriveName))
        {
            return drives[0];
        }

        return drives.FirstOrDefault(drive =>
                   string.Equals(drive.Name, options.DriveName, StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException(
                   $"未找到名为 {options.DriveName} 的文档库，现有：{string.Join(" / ", drives.Select(d => d.Name))}。");
    }

    private async Task<SharePointList> ResolveListAsync(string siteId, CancellationToken ct)
    {
        using var document = await GetJsonAsync($"sites/{siteId}/lists?$select=id,name,webUrl", ct);

        var lists = ReadCollection(document.RootElement)
            .Select(element => new SharePointList(
                ReadRequiredString(element, "id"),
                ReadString(element, "name"),
                ReadString(element, "webUrl")))
            .ToList();

        return lists.FirstOrDefault(list =>
                   string.Equals(list.Name, options.ListName, StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException(
                   $"未找到名为 {options.ListName} 的列表，现有：{string.Join(" / ", lists.Select(l => l.Name))}。");
    }

    private async Task<bool> IsArchivedAsync(string siteId, string listId, int ticketId, CancellationToken ct)
    {
        var filter = Uri.EscapeDataString($"fields/TicketId eq '{ticketId}'");
        var url = $"sites/{siteId}/lists/{listId}/items?$expand=fields&$filter={filter}";

        using var document = await GetJsonAsync(url, ct);
        return ReadCollection(document.RootElement).Any();
    }

    private async Task<string> CreateListItemAsync(
        string siteId,
        string listId,
        TicketArchiveMetadata metadata,
        CancellationToken ct)
    {
        var fields = new Dictionary<string, object?>
        {
            ["TicketId"] = metadata.TicketId.ToString(),
            ["Device"] = metadata.Device,
            ["ClosedBy"] = metadata.ClosedBy,
            ["ClosedAt"] = metadata.ClosedAt.ToString("o"),
            ["Status"] = metadata.Status,
            ["FileCount"] = metadata.FileCount,
            ["ArchiveUrl"] = metadata.ArchiveUrl,
        };

        using var content = JsonContent.Create(new { fields }, options: JsonOptions);
        using var response = await http.PostAsync($"sites/{siteId}/lists/{listId}/items", content, ct);
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return ReadRequiredString(document.RootElement, "id");
    }

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
    }

    private static IEnumerable<JsonElement> ReadCollection(JsonElement root) =>
        root.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : [];

    private static string ReadRequiredString(JsonElement element, string propertyName) =>
        ReadString(element, propertyName) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"SharePoint 响应缺少 {propertyName}。");

    private static string ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    private static string RenderHtml(Ticket ticket, string closedBy, DateTimeOffset closedAt) =>
        $$"""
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
            <dt>关闭人</dt><dd>{{WebUtility.HtmlEncode(closedBy)}}</dd>
            <dt>关闭时间</dt><dd>{{closedAt:yyyy-MM-dd HH:mm:ss}} UTC</dd>
          </dl>
        </body>
        </html>
        """;
}
