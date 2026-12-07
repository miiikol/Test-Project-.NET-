namespace GraphDemo;

/// <summary>
/// 按模式执行最小冒烟：delegated 验证 /me，application 验证 /users。
/// </summary>
public sealed class GraphSmokeRunner(GraphSmokeClient client)
{
    public async Task<IReadOnlyList<GraphSmokeResult>> RunAsync(
        string mode,
        CancellationToken ct = default)
    {
        return mode switch
        {
            GraphDemoOptions.ApplicationMode => [await client.GetUsersAsync(ct: ct)],
            _ => [await client.GetMeAsync(ct)],
        };
    }
}
