using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Maintenance.Api.Models;

namespace Maintenance.Api.SharePoint;

/// <summary>
/// 基于 Graph REST 的 SharePoint 归档：
/// 解析 site / drive / list → 生成 HTML + PDF + 附件 → 写入列表行；已归档直接跳过。
/// </summary>
public sealed class GraphSharePointArchiveService(
    HttpClient http,
    SharePointOptions options,
    IArchiveDocumentRenderer renderer,
    ITicketAttachmentProvider attachmentProvider) : ISharePointArchiveService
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

        var attachments = (await attachmentProvider.GetAttachmentsAsync(ticket, ct))
            .Where(attachment => !string.IsNullOrWhiteSpace(Path.GetFileName(attachment.FileName)))
            .ToList();

        // HTML + PDF 两个记录文件，加上真实附件数量。
        var fileCount = 2 + attachments.Count;
        var document = new TicketArchiveDocument(ticket, closedBy, closedAt, fileCount);

        var htmlUpload = await UploadAsync(
            drive.Id,
            ArchivePath($"ticket-{ticket.Id}.html"),
            Encoding.UTF8.GetBytes(renderer.RenderHtml(document)),
            "text/html",
            ct);

        await UploadAsync(
            drive.Id,
            ArchivePath($"ticket-{ticket.Id}.pdf"),
            renderer.RenderPdf(document),
            "application/pdf",
            ct);

        foreach (var attachment in attachments)
        {
            var fileName = Path.GetFileName(attachment.FileName);
            await UploadAsync(
                drive.Id,
                ArchivePath($"attachments/{fileName}"),
                attachment.Content,
                attachment.ContentType,
                ct);
        }

        var metadata = new TicketArchiveMetadata(
            ticket.Id,
            ticket.Device,
            closedBy,
            closedAt,
            TicketStatuses.Closed,
            fileCount,
            htmlUpload.WebUrl);

        var listItemId = await CreateListItemAsync(site.Id, list.Id, metadata, ct);
        return new TicketArchiveResult(listItemId, metadata);
    }

    private Task<SharePointUploadResult> UploadAsync(
        string driveId,
        string filePath,
        byte[] content,
        string contentType,
        CancellationToken ct) =>
        SharePointFileUploader.UploadAsync(
            http,
            driveId,
            filePath,
            content,
            options.SmallFileThresholdBytes,
            options.ChunkSizeBytes,
            contentType,
            ct);

    private string ArchivePath(string fileName)
    {
        var folder = options.ArchiveFolder.Trim('/');
        return string.IsNullOrEmpty(folder) ? fileName : $"{folder}/{fileName}";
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
}
