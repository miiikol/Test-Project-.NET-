using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using MsOptions = Microsoft.Extensions.Options.Options;
using TicketBot.Api;
using TicketBot.Options;
using Xunit;

namespace TicketBot.Tests;

public sealed class TicketApiClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private const string LoginJson = """
        {
          "accessToken": "token-1",
          "tokenType": "Bearer",
          "expiresAt": "2027-01-01T00:00:00Z",
          "user": { "username": "employee", "role": "Employee" }
        }
        """;

    [Fact]
    public async Task GetTicket_LogsInAndSendsBearerToken()
    {
        var handler = new QueueHandler()
            .Enqueue(HttpStatusCode.OK, LoginJson)
            .Enqueue(HttpStatusCode.OK, TicketJson(4, "打印机卡纸", "PRN-02", "Open", "2026-12-14T10:00:00Z"));

        var client = CreateClient(handler);

        var ticket = await client.GetTicketAsync(4);

        Assert.NotNull(ticket);
        Assert.Equal("打印机卡纸", ticket!.Title);
        Assert.Equal("PRN-02", ticket.Device);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("http://api.test/api/auth/login", handler.Requests[0].Url);
        Assert.Equal("http://api.test/api/tickets/4", handler.Requests[1].Url);
        Assert.Equal("Bearer token-1", handler.Requests[1].Authorization);
        Assert.Contains("employee", handler.Requests[0].Body);
    }

    [Fact]
    public async Task GetTicket_NotFound_ReturnsNull()
    {
        var handler = new QueueHandler()
            .Enqueue(HttpStatusCode.OK, LoginJson)
            .Enqueue(HttpStatusCode.NotFound);

        var client = CreateClient(handler);

        Assert.Null(await client.GetTicketAsync(404));
    }

    [Fact]
    public async Task ListStale_FiltersOldOpenTickets()
    {
        var openPage = $$"""
            {
              "items": [
                {{TicketJson(1, "旧工单", "EQ-001", "Open", "2026-12-14T10:00:00Z")}},
                {{TicketJson(2, "新工单", "EQ-002", "Open", "2026-12-14T11:30:00Z")}}
              ],
              "total": 2
            }
            """;

        var inProgressPage = $$"""
            {
              "items": [
                {{TicketJson(3, "处理中旧工单", "EQ-003", "InProgress", "2026-12-14T09:00:00Z")}}
              ],
              "total": 1
            }
            """;

        var handler = new QueueHandler()
            .Enqueue(HttpStatusCode.OK, LoginJson)
            .Enqueue(HttpStatusCode.OK, openPage)
            .Enqueue(HttpStatusCode.OK, inProgressPage);

        var client = CreateClient(handler);

        var stale = await client.ListStaleAsync(TimeSpan.FromMinutes(60));

        Assert.Equal(2, stale.Count);
        // 按创建时间升序：09:00 的处理中工单排在 10:00 的待处理工单之前。
        Assert.Equal([3, 1], stale.Select(ticket => ticket.Id).ToArray());
        Assert.Contains("status=Open", handler.Requests[1].Url);
        Assert.Contains("status=InProgress", handler.Requests[2].Url);
    }

    [Fact]
    public async Task GetTicket_LoginFails_ThrowsTicketApiException()
    {
        var handler = new QueueHandler().Enqueue(HttpStatusCode.Unauthorized, """{"title":"登录失败"}""");
        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<TicketApiException>(() => client.GetTicketAsync(4));
        Assert.Equal(401, exception.StatusCode);
    }

    private static TicketApiClient CreateClient(QueueHandler handler)
    {
        var options = MsOptions.Create(new TicketBotOptions
        {
            ApiBaseUrl = "http://api.test",
            Username = "employee",
            Password = "Employee#123",
        });

        return new TicketApiClient(new HttpClient(handler), options, new FixedTimeProvider(Now));
    }

    private static string TicketJson(
        int id,
        string title,
        string device,
        string status,
        string createdAt) =>
        $$"""
        {
          "id": {{id}},
          "title": "{{title}}",
          "device": "{{device}}",
          "status": "{{status}}",
          "createdAt": "{{createdAt}}"
        }
        """;

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed record RecordedRequest(HttpMethod Method, string Url, string? Authorization, string? Body);

    private sealed class QueueHandler : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new();

        public List<RecordedRequest> Requests { get; } = [];

        public QueueHandler Enqueue(HttpStatusCode statusCode, string? json = null)
        {
            var response = new HttpResponseMessage(statusCode);
            if (json is not null)
            {
                response.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            _responses.Enqueue(response);
            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            Requests.Add(new RecordedRequest(
                request.Method,
                request.RequestUri!.ToString(),
                request.Headers.Authorization?.ToString(),
                body));

            return _responses.Dequeue();
        }
    }
}

