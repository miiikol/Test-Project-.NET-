using Microsoft.Graph;

namespace Maintenance.Api.Graph;

public sealed record GraphEventItem(string? Subject, string? Start, string? TimeZone);

/// <summary>
/// 事件读取封装：显式 $select 只取需要字段，并跟随 @odata.nextLink 完成分页。
/// </summary>
public sealed class GraphEventReader(GraphServiceClient client)
{
    public async Task<IReadOnlyList<GraphEventItem>> GetUpcomingEventsAsync(
        string userId,
        int top = 5,
        CancellationToken ct = default)
    {
        var items = new List<GraphEventItem>();

        var page = await client.Users[userId].Events.GetAsync(config =>
        {
            config.QueryParameters.Top = top;
            config.QueryParameters.Select = ["subject", "start", "end"];
            config.QueryParameters.Orderby = ["start/dateTime"];
        }, ct);

        while (page is not null)
        {
            foreach (var calendarEvent in page.Value ?? [])
            {
                items.Add(new GraphEventItem(
                    calendarEvent.Subject,
                    calendarEvent.Start?.DateTime,
                    calendarEvent.Start?.TimeZone));
            }

            if (string.IsNullOrWhiteSpace(page.OdataNextLink))
            {
                break;
            }

            page = await client.Users[userId].Events
                .WithUrl(page.OdataNextLink)
                .GetAsync(cancellationToken: ct);
        }

        return items;
    }
}
