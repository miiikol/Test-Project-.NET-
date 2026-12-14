using System.Text.RegularExpressions;

namespace TicketBot.Bot;

public abstract record TicketCommand
{
    public sealed record Help : TicketCommand;

    public sealed record Lookup(int TicketId) : TicketCommand;

    public sealed record Echo(string Text) : TicketCommand;
}

/// <summary>把用户消息解析成命令；无法识别时回落到 Echo。</summary>
public static partial class TicketCommandParser
{
    public static TicketCommand Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new TicketCommand.Help();
        }

        var trimmed = text.Trim();

        if (trimmed.Equals("/help", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("help", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("帮助", StringComparison.OrdinalIgnoreCase))
        {
            return new TicketCommand.Help();
        }

        var match = TicketPattern().Match(trimmed);
        if (match.Success && int.TryParse(match.Groups["id"].Value, out var id) && id > 0)
        {
            return new TicketCommand.Lookup(id);
        }

        return new TicketCommand.Echo(trimmed);
    }

    // 支持：/ticket 4、ticket 4、查询工单 4、工单 4（可带 #）。
    [GeneratedRegex(
        @"^(?:/ticket|ticket|查询工单|工单)\s*#?(?<id>\d+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TicketPattern();
}
