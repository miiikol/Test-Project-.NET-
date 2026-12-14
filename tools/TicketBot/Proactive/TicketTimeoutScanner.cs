using System.Collections.Concurrent;
using Microsoft.Agents.Core.Models;
using Microsoft.Extensions.Options;
using TicketBot.Api;
using TicketBot.Bot;
using TicketBot.Options;

namespace TicketBot.Proactive;

/// <summary>
/// 超时扫描：找出未关闭且超过阈值的工单，向已知会话推送卡片。
/// 逻辑与网络解耦（ITicketReader / IProactiveChannel 可替换），便于单元测试。
/// </summary>
public sealed class TicketTimeoutScanner(
    ITicketReader reader,
    ConversationReferenceStore references,
    IProactiveChannel channel,
    IOptions<TicketBotOptions> options,
    TimeProvider timeProvider,
    ILogger<TicketTimeoutScanner> logger)
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _notified = new(StringComparer.Ordinal);

    public async Task<int> ScanAsync(CancellationToken ct = default)
    {
        var conversations = references.GetAll();
        if (conversations.Count == 0)
        {
            logger.LogDebug("没有已知会话，跳过超时扫描。");
            return 0;
        }

        var staleAfter = TimeSpan.FromMinutes(Math.Max(1, options.Value.Proactive.StaleAfterMinutes));
        var tickets = await reader.ListStaleAsync(staleAfter, ct);
        var sent = 0;

        foreach (var ticket in tickets)
        {
            foreach (var reference in conversations)
            {
                var key = $"{ticket.Id}|{reference.Conversation?.Id}";
                if (!_notified.TryAdd(key, timeProvider.GetUtcNow()))
                {
                    continue;
                }

                try
                {
                    var activity = MessageFactory.Attachment(
                        TicketCardBuilder.BuildAttachment(ticket, options.Value.TicketOpenUrlTemplate));

                    await channel.SendAsync(reference, activity, ct);
                    sent++;
                }
                catch (Exception ex)
                {
                    // 发送失败允许下一轮重试。
                    _notified.TryRemove(key, out _);
                    logger.LogWarning(ex, "工单 {TicketId} 超时提醒发送失败。", ticket.Id);
                }
            }
        }

        if (sent > 0)
        {
            logger.LogInformation("已发送 {Count} 条工单超时提醒。", sent);
        }

        return sent;
    }
}
