using Maintenance.Api.Models;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Users.Item.SendMail;

namespace Maintenance.Api.Graph;

/// <summary>
/// 基于 GraphServiceClient 的通知实现：
/// 邮件走 /users/{id}/sendMail，日历走 /users/{id}/events。
/// </summary>
public sealed class GraphNotificationService(GraphServiceClient client, GraphOptions options) : IGraphNotificationService
{
    public async Task NotifyTicketCreatedAsync(Ticket ticket, CancellationToken ct = default)
    {
        await SendEmailAsync(ticket, ct);
        await CreateCalendarEventAsync(ticket, ct);
    }

    private async Task SendEmailAsync(Ticket ticket, CancellationToken ct)
    {
        var request = new SendMailPostRequestBody
        {
            Message = new Message
            {
                Subject = Subject(ticket),
                Body = new ItemBody
                {
                    ContentType = BodyType.Text,
                    Content = BodyText(ticket),
                },
                ToRecipients =
                [
                    new Recipient
                    {
                        EmailAddress = new EmailAddress { Address = options.MailRecipient },
                    },
                ],
            },
            SaveToSentItems = false,
        };

        await client.Users[options.MailSenderUserId].SendMail.PostAsync(request, cancellationToken: ct);
    }

    private async Task CreateCalendarEventAsync(Ticket ticket, CancellationToken ct)
    {
        // Graph 的 dateTime 不带时区偏移，时区由 timeZone 字段单独声明。
        var start = DateTimeOffset.UtcNow;
        var calendarEvent = new Microsoft.Graph.Models.Event
        {
            Subject = Subject(ticket),
            Body = new ItemBody
            {
                ContentType = BodyType.Text,
                Content = BodyText(ticket),
            },
            Start = new DateTimeTimeZone
            {
                DateTime = start.ToString("yyyy-MM-ddTHH:mm:ss"),
                TimeZone = options.TimeZoneId,
            },
            End = new DateTimeTimeZone
            {
                DateTime = start.AddMinutes(options.EventDurationMinutes).ToString("yyyy-MM-ddTHH:mm:ss"),
                TimeZone = options.TimeZoneId,
            },
        };

        await client.Users[options.EffectiveCalendarUserId].Events.PostAsync(calendarEvent, cancellationToken: ct);
    }

    private static string Subject(Ticket ticket) => $"[维修工单 #{ticket.Id}] {ticket.Title}";

    private static string BodyText(Ticket ticket) =>
        $"设备：{ticket.Device}{Environment.NewLine}" +
        $"状态：{ticket.Status}{Environment.NewLine}" +
        $"创建时间：{ticket.CreatedAt:yyyy-MM-dd HH:mm:ss} UTC";
}
