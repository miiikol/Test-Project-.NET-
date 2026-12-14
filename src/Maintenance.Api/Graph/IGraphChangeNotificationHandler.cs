using System.Text.Json;

namespace Maintenance.Api.Graph;

/// <summary>
/// 处理已通过 clientState 校验且未重复的 Graph 变更通知。
/// 默认实现为空操作，真实业务处理可替换该注册。
/// </summary>
public interface IGraphChangeNotificationHandler
{
    Task HandleAsync(JsonElement notification, CancellationToken ct = default);
}

public sealed class NoOpGraphChangeNotificationHandler : IGraphChangeNotificationHandler
{
    public Task HandleAsync(JsonElement notification, CancellationToken ct = default) =>
        Task.CompletedTask;
}
