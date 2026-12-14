using System.Text.Json;
using TicketBot.Api;
using TicketBot.Bot;
using Xunit;

namespace TicketBot.Tests;

public sealed class TicketCardBuilderTests
{
    private static readonly TicketSummary Ticket = new(
        4,
        "打印机卡纸",
        "PRN-02",
        "Open",
        new DateTime(2026, 12, 14, 1, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void BuildJson_ContainsTicketFieldsAndOpenUrl()
    {
        var json = TicketCardBuilder.BuildJson(Ticket, "http://localhost:5173/?ticket={id}");

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("AdaptiveCard", root.GetProperty("type").GetString());
        Assert.Equal("http://adaptivecards.io/schemas/adaptive-card.json", root.GetProperty("$schema").GetString());
        Assert.Equal("工单 #4", root.GetProperty("body")[0].GetProperty("text").GetString());

        var facts = root.GetProperty("body")[2].GetProperty("facts");
        var values = facts.EnumerateArray()
            .ToDictionary(
                fact => fact.GetProperty("title").GetString()!,
                fact => fact.GetProperty("value").GetString()!);

        Assert.Equal("PRN-02", values["设备"]);
        Assert.Contains("待处理", values["状态"]);

        var action = root.GetProperty("actions")[0];
        Assert.Equal("Action.OpenUrl", action.GetProperty("type").GetString());
        Assert.Equal("打开工单", action.GetProperty("title").GetString());
        Assert.Equal("http://localhost:5173/?ticket=4", action.GetProperty("url").GetString());
    }

    [Fact]
    public void BuildAttachment_UsesAdaptiveCardContentType()
    {
        var attachment = TicketCardBuilder.BuildAttachment(Ticket, "http://localhost:5173/?ticket={id}");

        Assert.Equal("application/vnd.microsoft.card.adaptive", attachment.ContentType);
        Assert.NotNull(attachment.Content);
    }

    [Fact]
    public void DefaultOptions_OpenUrlTargetsTabInsteadOfSecuredApi()
    {
        // 回归：按钮必须打开 Tab（可选 ?ticket=），而不是需要鉴权的 API JSON（否则点开是 401）。
        var template = new TicketBot.Options.TicketBotOptions().TicketOpenUrlTemplate;

        Assert.Contains(":5173", template);
        Assert.Contains("?ticket={id}", template);
        Assert.DoesNotContain("/api/tickets/", template);
    }
}
