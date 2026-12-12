using System.Net;
using System.Text.Json;
using Maintenance.Api.Graph;
using Maintenance.Api.Models;
using Xunit;

namespace Maintenance.Api.Tests.Graph;

public sealed class GraphNotificationServiceTests
{
    [Fact]
    public async Task NotifyTicketCreated_SendsMailWithExpectedRecipientAndSubject()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.Accepted)
            .Enqueue(HttpStatusCode.Created, """{"id":"event-1","subject":"created"}""");
        var service = new GraphNotificationService(GraphTestFactory.CreateClient(handler), GraphTestFactory.CreateOptions());
        var ticket = new Ticket(42, "打印机卡纸", "HP LaserJet", TicketStatuses.Open, new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc));

        await service.NotifyTicketCreatedAsync(ticket);

        var mail = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, mail.Method);
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/users/sender@contoso.com/sendMail",
            Uri.UnescapeDataString(mail.Uri));

        using var payload = JsonDocument.Parse(mail.Body);
        // SDK 6.12 的 sendMail 请求体顶层使用 PascalCase（Message / SaveToSentItems）。
        var message = GetProperty(payload.RootElement, "message");
        var subject = GetProperty(message, "subject").GetString();

        Assert.Contains("#42", subject);
        Assert.Contains("打印机卡纸", subject);
        Assert.Equal(
            "ops@contoso.com",
            GetProperty(GetProperty(GetProperty(message, "toRecipients")[0], "emailAddress"), "address").GetString());
        Assert.Contains("HP LaserJet", GetProperty(GetProperty(message, "body"), "content").GetString());
    }

    [Fact]
    public async Task NotifyTicketCreated_CreatesCalendarEventWithChinaTimeZone()
    {
        var handler = new RecordingHandler()
            .Enqueue(HttpStatusCode.Accepted)
            .Enqueue(HttpStatusCode.Created, """{"id":"event-1","subject":"created"}""");
        var service = new GraphNotificationService(GraphTestFactory.CreateClient(handler), GraphTestFactory.CreateOptions());
        var ticket = new Ticket(7, "更换硬盘", "ThinkPad X1", TicketStatuses.Open, new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc));

        await service.NotifyTicketCreatedAsync(ticket);

        var calendar = handler.Requests[1];
        Assert.Equal(HttpMethod.Post, calendar.Method);
        Assert.Equal(
            "https://graph.microsoft.com/v1.0/users/calendar@contoso.com/events",
            Uri.UnescapeDataString(calendar.Uri));

        using var payload = JsonDocument.Parse(calendar.Body);
        var root = payload.RootElement;
        Assert.Contains("更换硬盘", root.GetProperty("subject").GetString());

        var start = root.GetProperty("start");
        var end = root.GetProperty("end");
        Assert.Equal("China Standard Time", start.GetProperty("timeZone").GetString());
        Assert.Equal("China Standard Time", end.GetProperty("timeZone").GetString());
        Assert.False(string.IsNullOrWhiteSpace(start.GetProperty("dateTime").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(end.GetProperty("dateTime").GetString()));
    }

    private static JsonElement GetProperty(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        throw new KeyNotFoundException($"JSON 中缺少属性 {name}：{element.GetRawText()}");
    }
}
