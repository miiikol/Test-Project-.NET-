using System.Net;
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

    private const string UploadJson =
        """{"id":"file-1","webUrl":"https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-42.html"}""";

    [Fact]
    public async Task Archive_ResolvesSiteDriveList_UploadsHtml_WritesListRow()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.OK, SiteJson)
            .Enqueue(HttpStatusCode.OK, DrivesJson)
            .Enqueue(HttpStatusCode.OK, ListsJson)
            .Enqueue(HttpStatusCode.OK, """{"value":[]}""")
            .Enqueue(HttpStatusCode.Created, UploadJson)
            .Enqueue(HttpStatusCode.Created, """{"id":"item-1"}""");
        using var http = CreateHttp(handler);

        var service = new GraphSharePointArchiveService(http, CreateOptions());
        var ticket = new Ticket(
            42,
            "打印机卡纸",
            "HP-01",
            TicketStatuses.Closed,
            new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc));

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
        Assert.Equal(1, result.Metadata.FileCount);
        Assert.Equal(
            "https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-42.html",
            result.Metadata.ArchiveUrl);

        Assert.Equal(6, handler.Requests.Count);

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

        Assert.Equal(
            "https://graph.microsoft.com/v1.0/drives/drive-1/root:/TicketArchives/ticket-42.html:/content",
            handler.Requests[4].Uri);
        Assert.Contains("打印机卡纸", handler.Requests[4].Body);
        Assert.Contains("admin", handler.Requests[4].Body);

        using var row = JsonDocument.Parse(handler.Requests[5].Body);
        var fields = row.RootElement.GetProperty("fields");
        Assert.Equal("42", fields.GetProperty("TicketId").GetString());
        Assert.Equal("HP-01", fields.GetProperty("Device").GetString());
        Assert.Equal("admin", fields.GetProperty("ClosedBy").GetString());
        Assert.Equal("Closed", fields.GetProperty("Status").GetString());
        Assert.Equal(1, fields.GetProperty("FileCount").GetInt32());
        Assert.Equal(
            "https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-42.html",
            fields.GetProperty("ArchiveUrl").GetString());
        Assert.False(string.IsNullOrWhiteSpace(fields.GetProperty("ClosedAt").GetString()));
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

        var service = new GraphSharePointArchiveService(http, CreateOptions());
        var ticket = new Ticket(
            42,
            "打印机卡纸",
            "HP-01",
            TicketStatuses.Closed,
            new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc));

        var result = await service.ArchiveClosedTicketAsync(
            ticket,
            "admin",
            new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.Null(result);
        Assert.Equal(4, handler.Requests.Count);
    }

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
}
