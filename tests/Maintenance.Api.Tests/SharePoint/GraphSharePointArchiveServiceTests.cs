using System.Net;
using System.Text;
using System.Text.Json;
using Maintenance.Api.Models;
using Maintenance.Api.SharePoint;
using Maintenance.Api.Tests.Graph;
using Xunit;

namespace Maintenance.Api.Tests.SharePoint;

public sealed class GraphSharePointArchiveServiceTests
{
    private const string SiteJson =
        """{"id":"site-1","webUrl":"https://contoso.sharepoint.com/sites/maintenance","displayName":"Maintenance"}""";

    private const string DrivesJson =
        """{"value":[{"id":"drive-1","name":"Documents","webUrl":"https://contoso.sharepoint.com/sites/maintenance/Documents"}]}""";

    private const string ListsJson =
        """{"value":[{"id":"list-1","name":"TicketArchives","webUrl":"https://contoso.sharepoint.com/sites/maintenance/Lists/TicketArchives"}]}""";

    private const string HtmlUploadJson =
        """{"id":"file-1","webUrl":"https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-42.html"}""";

    private const string PdfUploadJson =
        """{"id":"file-2","webUrl":"https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-42.pdf"}""";

    [Fact]
    public async Task Archive_ResolvesSiteDriveList_UploadsHtmlAndPdf_WritesListRow()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.OK, SiteJson)
            .Enqueue(HttpStatusCode.OK, DrivesJson)
            .Enqueue(HttpStatusCode.OK, ListsJson)
            .Enqueue(HttpStatusCode.OK, """{"value":[]}""")
            .Enqueue(HttpStatusCode.Created, HtmlUploadJson)
            .Enqueue(HttpStatusCode.Created, PdfUploadJson)
            .Enqueue(HttpStatusCode.Created, """{"id":"item-1"}""");
        using var http = CreateHttp(handler);

        var service = CreateService(http);
        var ticket = CreateTicket();

        var result = await service.ArchiveClosedTicketAsync(
            ticket,
            "admin",
            new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.NotNull(result);
        Assert.Equal("item-1", result!.ListItemId);
        Assert.Equal(42, result.Metadata.TicketId);
        Assert.Equal("HP-01", result.Metadata.Device);
        Assert.Equal("admin", result.Metadata.ClosedBy);
        Assert.Equal("Closed", result.Metadata.Status);
        Assert.Equal(2, result.Metadata.FileCount);
        Assert.Equal(
            "https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-42.html",
            result.Metadata.ArchiveUrl);

        Assert.Equal(7, handler.Requests.Count);

        Assert.Equal(
            "https://graph.microsoft.com/v1.0/sites/site-1?$select=id,webUrl,displayName",
            handler.Requests[0].Uri);
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/sites/site-1/drives?$select=id,name,webUrl",
            handler.Requests[1].Uri);
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/sites/site-1/lists?$select=id,name,webUrl",
            handler.Requests[2].Uri);

        var itemsUri = Uri.UnescapeDataString(handler.Requests[3].Uri);
        Assert.Contains("$expand=fields", itemsUri);
        Assert.Contains("$filter=fields/TicketId eq '42'", itemsUri);

        var htmlUpload = handler.Requests[4];
        Assert.Equal(HttpMethod.Put, htmlUpload.Method);
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/drives/drive-1/root:/TicketArchives/ticket-42.html:/content",
            htmlUpload.Uri);
        Assert.Equal("text/html", htmlUpload.ContentType);
        Assert.Contains("打印机卡纸", htmlUpload.Body);
        Assert.Contains("admin", htmlUpload.Body);

        var pdfUpload = handler.Requests[5];
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/drives/drive-1/root:/TicketArchives/ticket-42.pdf:/content",
            pdfUpload.Uri);
        Assert.Equal("application/pdf", pdfUpload.ContentType);
        Assert.StartsWith("%PDF-1.4", pdfUpload.Body);
        Assert.Contains("Ticket #42", pdfUpload.Body);

        using var row = JsonDocument.Parse(handler.Requests[6].Body);
        var fields = row.RootElement.GetProperty("fields");
        Assert.Equal("42", fields.GetProperty("TicketId").GetString());
        Assert.Equal("HP-01", fields.GetProperty("Device").GetString());
        Assert.Equal("admin", fields.GetProperty("ClosedBy").GetString());
        Assert.Equal("Closed", fields.GetProperty("Status").GetString());
        Assert.Equal(2, fields.GetProperty("FileCount").GetInt32());
        Assert.Equal(
            "https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-42.html",
            fields.GetProperty("ArchiveUrl").GetString());
        Assert.False(string.IsNullOrWhiteSpace(fields.GetProperty("ClosedAt").GetString()));
    }

    [Fact]
    public async Task Archive_WithAttachments_UploadsThemAndCountsFiles()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.OK, SiteJson)
            .Enqueue(HttpStatusCode.OK, DrivesJson)
            .Enqueue(HttpStatusCode.OK, ListsJson)
            .Enqueue(HttpStatusCode.OK, """{"value":[]}""")
            .Enqueue(HttpStatusCode.Created, HtmlUploadJson)
            .Enqueue(HttpStatusCode.Created, PdfUploadJson)
            .Enqueue(HttpStatusCode.Created, """{"id":"attachment-1","webUrl":"https://contoso.sharepoint.com/sites/maintenance/TicketArchives/attachments/report.txt"}""")
            .Enqueue(HttpStatusCode.Created, """{"id":"item-1"}""");
        using var http = CreateHttp(handler);

        var service = CreateService(
            http,
            new FakeAttachmentProvider(
                new TicketAttachment("report.txt", "text/plain", Encoding.UTF8.GetBytes("检查报告"))));
        var ticket = CreateTicket();

        var result = await service.ArchiveClosedTicketAsync(
            ticket,
            "admin",
            new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.NotNull(result);
        Assert.Equal(3, result!.Metadata.FileCount);

        Assert.Equal(8, handler.Requests.Count);
        var attachmentUpload = handler.Requests[6];
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/drives/drive-1/root:/TicketArchives/attachments/report.txt:/content",
            attachmentUpload.Uri);
        Assert.Equal("text/plain", attachmentUpload.ContentType);
        Assert.Equal("检查报告", attachmentUpload.Body);

        using var row = JsonDocument.Parse(handler.Requests[7].Body);
        Assert.Equal(3, row.RootElement.GetProperty("fields").GetProperty("FileCount").GetInt32());
    }

    [Fact]
    public async Task Archive_ExistingTicket_IsIdempotent()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.OK, SiteJson)
            .Enqueue(HttpStatusCode.OK, DrivesJson)
            .Enqueue(HttpStatusCode.OK, ListsJson)
            .Enqueue(HttpStatusCode.OK, """{"value":[{"id":"existing-item","fields":{"TicketId":"42"}}]}""");
        using var http = CreateHttp(handler);

        var service = CreateService(http);

        var result = await service.ArchiveClosedTicketAsync(
            CreateTicket(),
            "admin",
            new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.Null(result);
        Assert.Equal(4, handler.Requests.Count);
    }

    private static Ticket CreateTicket() => new(
        42,
        "打印机卡纸",
        "HP-01",
        TicketStatuses.Closed,
        new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc));

    private static GraphSharePointArchiveService CreateService(
        HttpClient http,
        ITicketAttachmentProvider? attachmentProvider = null) =>
        new(
            http,
            CreateOptions(),
            new SimpleArchiveDocumentRenderer(),
            attachmentProvider ?? new NoOpTicketAttachmentProvider());

    private static HttpClient CreateHttp(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("https://graph.microsoft.com/v1.0/") };

    private static SharePointOptions CreateOptions() => new()
    {
        Enabled = true,
        SiteId = "site-1",
        DriveName = "Documents",
        ListName = "TicketArchives",
        ArchiveFolder = "TicketArchives",
        SmallFileThresholdBytes = 4 * 1024 * 1024,
        ChunkSizeBytes = SharePointOptions.ChunkGranularity,
    };

    private sealed class FakeAttachmentProvider(params TicketAttachment[] attachments)
        : ITicketAttachmentProvider
    {
        public Task<IReadOnlyList<TicketAttachment>> GetAttachmentsAsync(
            Ticket ticket,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TicketAttachment>>(attachments);
    }
}
