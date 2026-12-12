namespace Maintenance.Api.Graph;

/// <summary>
/// 共享的 Graph HTTP 管道（Bearer + 重试），供批处理、订阅与 SharePoint 复用。
/// 单独包装一层，避免向 DI 注册裸 <see cref="HttpClient"/> 造成歧义。
/// </summary>
public sealed class GraphHttpClient(HttpClient http)
{
    public HttpClient Http { get; } = http;
}
