using System.Net;
using Maintenance.Api.Graph;
using Xunit;

namespace Maintenance.Api.Tests.Graph;

public sealed class GraphEventReaderTests
{
    private const string NextLink =
        "https://graph.microsoft.com/v1.0/users/u1/events?$skiptoken=page2&$select=subject,start,end";

    [Fact]
    public async Task GetUpcomingEvents_UsesSelectAndFollowsNextLink()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.OK, $$"""
                {
                  "value": [
                    {
                      "subject": "第一页事件",
                      "start": { "dateTime": "2026-12-12T10:00:00.0000000", "timeZone": "China Standard Time" },
                      "end": { "dateTime": "2026-12-12T10:30:00.0000000", "timeZone": "China Standard Time" }
                    }
                  ],
                  "@odata.nextLink": "{{NextLink}}"
                }
                """)
            .Enqueue(HttpStatusCode.OK, """
                {
                  "value": [
                    {
                      "subject": "第二页事件",
                      "start": { "dateTime": "2026-12-12T11:00:00.0000000", "timeZone": "China Standard Time" },
                      "end": { "dateTime": "2026-12-12T11:30:00.0000000", "timeZone": "China Standard Time" }
                    }
                  ]
                }
                """);

        var reader = new GraphEventReader(GraphTestFactory.CreateClient(handler));

        var items = await reader.GetUpcomingEventsAsync("u1", top: 5);

        Assert.Equal(2, items.Count);
        Assert.Equal("第一页事件", items[0].Subject);
        Assert.Equal("第二页事件", items[1].Subject);
        Assert.All(items, item => Assert.Equal("China Standard Time", item.TimeZone));

        Assert.Equal(2, handler.Requests.Count);

        var firstUri = Uri.UnescapeDataString(handler.Requests[0].Uri);
        Assert.Contains("/v1.0/users/u1/events", firstUri);
        Assert.Contains("$select=subject,start,end", firstUri);
        Assert.Contains("$top=5", firstUri);
        Assert.Contains("$orderby=start/dateTime", firstUri);

        Assert.Equal(NextLink, handler.Requests[1].Uri);
    }
}
