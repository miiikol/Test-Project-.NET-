using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Agents.Core.Models;
using TicketBot.Api;

namespace TicketBot.Bot;

/// <summary>把工单渲染成 Adaptive Card：工单号 / 标题 / 设备 / 状态 + 打开工单按钮。</summary>
public static class TicketCardBuilder
{
    public const string AdaptiveCardContentType = "application/vnd.microsoft.card.adaptive";

    private static readonly IReadOnlyDictionary<string, string> StatusLabels =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Open"] = "待处理",
            ["InProgress"] = "处理中",
            ["Closed"] = "已关闭",
        };

    public static string BuildJson(TicketSummary ticket, string openUrlTemplate)
    {
        var card = new JsonObject
        {
            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
            ["type"] = "AdaptiveCard",
            ["version"] = "1.5",
            ["body"] = new JsonArray(
                new JsonObject
                {
                    ["type"] = "TextBlock",
                    ["size"] = "Medium",
                    ["weight"] = "Bolder",
                    ["text"] = $"工单 #{ticket.Id}",
                },
                new JsonObject
                {
                    ["type"] = "TextBlock",
                    ["text"] = ticket.Title,
                    ["wrap"] = true,
                    ["spacing"] = "None",
                },
                new JsonObject
                {
                    ["type"] = "FactSet",
                    ["facts"] = new JsonArray(
                        Fact("设备", ticket.Device),
                        Fact("状态", StatusLabel(ticket.Status)),
                        Fact("创建时间", ticket.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"))),
                }),
            ["actions"] = new JsonArray(
                new JsonObject
                {
                    ["type"] = "Action.OpenUrl",
                    ["title"] = "打开工单",
                    ["url"] = openUrlTemplate.Replace("{id}", ticket.Id.ToString()),
                }),
        };

        return card.ToJsonString();
    }

    public static Attachment BuildAttachment(TicketSummary ticket, string openUrlTemplate) =>
        new()
        {
            ContentType = AdaptiveCardContentType,
            Content = JsonSerializer.Deserialize<JsonElement>(BuildJson(ticket, openUrlTemplate)),
        };

    private static JsonObject Fact(string title, string value) =>
        new()
        {
            ["title"] = title,
            ["value"] = value,
        };

    private static string StatusLabel(string status) =>
        StatusLabels.TryGetValue(status, out var label) ? $"{label}（{status}）" : status;
}
