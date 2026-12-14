using System.Net;
using System.Text;
using Maintenance.Api.SharePoint;
using Maintenance.Api.Tests.Graph;
using Xunit;

namespace Maintenance.Api.Tests.SharePoint;

public sealed class SharePointFileUploaderTests
{
    private const int ChunkSize = SharePointOptions.ChunkGranularity;

    [Fact]
    public async Task SmallFile_UsesSinglePut()
    {
        var handler = new RecordingHandler().Enqueue(
            HttpStatusCode.Created,
            """{"id":"file-1","webUrl":"https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-1.html"}""");
        using var http = CreateHttp(handler);

        var content = Encoding.UTF8.GetBytes("<html>small</html>");
        var result = await SharePointFileUploader.UploadAsync(
            http,
            "drive-1",
            "TicketArchives/ticket-1.html",
            content,
            smallFileThresholdBytes: 4 * 1024 * 1024,
            chunkSizeBytes: ChunkSize,
            contentType: "text/html");

        Assert.Equal("file-1", result.ItemId);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/drives/drive-1/root:/TicketArchives/ticket-1.html:/content",
            request.Uri);
        Assert.Equal("text/html", request.ContentType);
        Assert.Contains("<html>small</html>", request.Body);
    }

    [Fact]
    public async Task LargeFile_UsesUploadSessionWithContentRange()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.OK, """{"uploadUrl":"https://upload.example/upload-1"}""")
            .Enqueue(HttpStatusCode.Accepted)
            .Enqueue(HttpStatusCode.Created, """{"id":"file-2","webUrl":"https://contoso.sharepoint.com/sites/maintenance/TicketArchives/ticket-2.html"}""");
        using var http = CreateHttp(handler);

        var content = new byte[ChunkSize + 100];
        var result = await SharePointFileUploader.UploadAsync(
            http,
            "drive-1",
            "TicketArchives/ticket-2.html",
            content,
            smallFileThresholdBytes: 1,
            chunkSizeBytes: ChunkSize,
            contentType: "text/html");

        Assert.Equal("file-2", result.ItemId);
        Assert.Equal(3, handler.Requests.Count);

        var session = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, session.Method);
        Assert.EndsWith(
            "/drives/drive-1/root:/TicketArchives/ticket-2.html:/createUploadSession",
            session.Uri);

        var firstChunk = handler.Requests[1];
        Assert.Equal(HttpMethod.Put, firstChunk.Method);
        Assert.Equal("https://upload.example/upload-1", firstChunk.Uri);
        Assert.Equal($"bytes 0-{ChunkSize - 1}/{content.Length}", firstChunk.ContentRange);

        var lastChunk = handler.Requests[2];
        Assert.Equal($"bytes {ChunkSize}-{content.Length - 1}/{content.Length}", lastChunk.ContentRange);
    }

    [Fact]
    public async Task InvalidChunkSize_Throws()
    {
        using var http = CreateHttp(new RecordingHandler());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            SharePointFileUploader.UploadAsync(
                http,
                "drive-1",
                "ticket-1.html",
                new byte[1],
                smallFileThresholdBytes: 1,
                chunkSizeBytes: 1_000,
                contentType: "text/html"));
    }

    private static HttpClient CreateHttp(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("https://graph.microsoft.com/v1.0/") };
}
