using Microsoft.Agents.Authentication;
using Microsoft.Agents.Builder;
using Microsoft.Agents.Builder.Adapters;
using Microsoft.Agents.Core.Models;
using Microsoft.Extensions.Options;
using TicketBot.Options;

namespace TicketBot.Proactive;

public interface IProactiveChannel
{
    Task SendAsync(ConversationReference reference, IActivity activity, CancellationToken ct = default);
}

/// <summary>
/// 通过 ChannelAdapter.ContinueConversationAsync 发送主动消息。
/// anonymous Playground 可用；真实 Teams 渠道需 AppId / 凭据（待租户）。
/// </summary>
public sealed class AdapterProactiveChannel(
    IChannelAdapterRegistry adapters,
    IOptions<TicketBotOptions> options,
    ILogger<AdapterProactiveChannel> logger) : IProactiveChannel
{
    public async Task SendAsync(
        ConversationReference reference,
        IActivity activity,
        CancellationToken ct = default)
    {
        var adapter = adapters.GetDefault();
        if (adapter is null)
        {
            logger.LogWarning("没有可用的 ChannelAdapter，跳过主动通知。");
            return;
        }

        // anonymous Playground 无真实凭据；真实 Teams 渠道需改为托管身份 / 证书。
        var identity = AgentClaims.CreateIdentity(
            options.Value.AppId,
            anonymous: true,
            appId: options.Value.AppId);

        await adapter.ContinueConversationAsync(
            identity,
            reference,
            async (turnContext, token) =>
            {
                await turnContext.SendActivityAsync(activity, token);
            },
            ct);
    }
}
