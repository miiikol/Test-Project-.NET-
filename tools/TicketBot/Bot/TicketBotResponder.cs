using Microsoft.Agents.Core.Models;
using Microsoft.Extensions.Options;
using TicketBot.Api;
using TicketBot.Options;

namespace TicketBot.Bot;

/// <summary>
/// 根据用户文本生成回复活动。与 ITurnContext 解耦，便于无网络单元测试。
/// </summary>
public sealed class TicketBotResponder(
    ITicketReader reader,
    IOptions<TicketBotOptions> options,
    ILogger<TicketBotResponder> logger)
{
    public const string HelpText =
        "可用命令：\n" +
        "• /ticket 4 或「查询工单 4」：查询工单并返回卡片\n" +
        "• /help：查看帮助\n" +
        "• 其他任意文本：原样 echo";

    public async Task<IActivity> CreateReplyAsync(string? text, CancellationToken ct = default)
    {
        var command = TicketCommandParser.Parse(text);

        switch (command)
        {
            case TicketCommand.Help:
                return MessageFactory.Text(HelpText);

            case TicketCommand.Lookup lookup:
                return await LookupAsync(lookup.TicketId, ct);

            default:
                return MessageFactory.Text($"Echo: {text}");
        }
    }

    private async Task<IActivity> LookupAsync(int ticketId, CancellationToken ct)
    {
        try
        {
            var ticket = await reader.GetTicketAsync(ticketId, ct);
            if (ticket is null)
            {
                return MessageFactory.Text($"未找到工单 #{ticketId}，请确认工单号是否正确。");
            }

            return MessageFactory.Attachment(
                TicketCardBuilder.BuildAttachment(ticket, options.Value.TicketOpenUrlTemplate));
        }
        catch (TicketApiException ex)
        {
            logger.LogWarning(ex, "查询工单 {TicketId} 失败：{Status}", ticketId, ex.StatusCode);
            return MessageFactory.Text(
                $"查询工单 #{ticketId} 失败（HTTP {ex.StatusCode}）。请确认 Maintenance.Api 已启动。");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "查询工单 {TicketId} 失败。", ticketId);
            return MessageFactory.Text(
                $"查询工单 #{ticketId} 失败。请确认 Maintenance.Api 已在 {options.Value.ApiBaseUrl} 启动。");
        }
    }
}
