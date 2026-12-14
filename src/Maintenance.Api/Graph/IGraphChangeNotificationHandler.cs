using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Maintenance.Api.Graph;

/// <summary>
/// 处理已通过 clientState 校验且未重复的 Graph 变更通知。
/// 默认实现为空操作，真实业务处理可替换该注册。
/// </summary>
public interface IGraphChangeNotificationHandler
{
    Task HandleAsync(JsonElement notification, CancellationToken ct = default);
}

/// <summary>
/// 默认通知处理器：webhook 只负责校验与去重，业务处理尚未接入。
/// 记录 Debug 日志便于排查「通知已到达但业务未处理」。
/// </summary>
public sealed class NoOpGraphChangeNotificationHandler(
    ILogger<NoOpGraphChangeNotificationHandler>? logger = null) : IGraphChangeNotificationHandler
{
    public Task HandleAsync(JsonElement notification, CancellationToken ct = default)
    {
        logger?.LogDebug("Graph 变更通知已通过校验与去重，但业务处理为 NoOp。");
        return Task.CompletedTask;
    }
}
