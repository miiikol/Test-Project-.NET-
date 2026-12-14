using Microsoft.Agents.Builder;
using Microsoft.Agents.Core.Models;
using TicketBot.Proactive;

namespace TicketBot.Bot;

/// <summary>
/// Echo / 查询 / 卡片 Bot。Playground anonymous 模式直接 POST /api/messages。
/// </summary>
public sealed class TicketBotAgent(
    TicketBotResponder responder,
    ConversationReferenceStore references,
    ILogger<TicketBotAgent> logger) : IAgent
{
    public async Task OnTurnAsync(ITurnContext turnContext, CancellationToken cancellationToken = default)
    {
        if (turnContext.Activity.Type != ActivityTypes.Message)
        {
            return;
        }

        // 记录会话引用，供主动通知（超时扫描）使用。
        references.Save(turnContext.Activity.GetConversationReference());

        var reply = await responder.CreateReplyAsync(turnContext.Activity.Text, cancellationToken);
        await turnContext.SendActivityAsync(reply, cancellationToken);

        logger.LogInformation(
            "已回复会话 {ConversationId}，文本：{Text}",
            turnContext.Activity.Conversation?.Id,
            turnContext.Activity.Text);
    }
}
