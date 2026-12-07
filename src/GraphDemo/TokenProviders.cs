using Microsoft.Identity.Client;

namespace GraphDemo;

/// <summary>
/// 最小契约：为 Graph 请求提供访问令牌。
/// </summary>
public interface IGraphTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken ct = default);
}

/// <summary>
/// Delegated：代表登录用户获取令牌，需要租户与用户交互。
/// </summary>
public sealed class DelegatedTokenProvider(GraphDemoOptions options) : IGraphTokenProvider
{
    private readonly IPublicClientApplication _app = PublicClientApplicationBuilder
        .Create(options.ClientId)
        .WithTenantId(options.TenantId)
        .WithRedirectUri("http://localhost")
        .Build();

    public async Task<string> GetAccessTokenAsync(CancellationToken ct = default)
    {
        AuthenticationResult result;

        if (options.UseDeviceCode)
        {
            result = await _app
                .AcquireTokenWithDeviceCode(options.Scopes, code =>
                {
                    Console.WriteLine(code.Message);
                    return Task.CompletedTask;
                })
                .ExecuteAsync(ct);
        }
        else
        {
            result = await _app
                .AcquireTokenInteractive(options.Scopes)
                .ExecuteAsync(ct);
        }

        return result.AccessToken;
    }
}

/// <summary>
/// Application：使用客户端密钥获取应用令牌，不需要用户。
/// </summary>
public sealed class ApplicationTokenProvider(GraphDemoOptions options) : IGraphTokenProvider
{
    private readonly IConfidentialClientApplication _app = ConfidentialClientApplicationBuilder
        .Create(options.ClientId)
        .WithClientSecret(options.ClientSecret ??
            throw new InvalidOperationException("application 模式缺少 ClientSecret。"))
        .WithTenantId(options.TenantId)
        .Build();

    public async Task<string> GetAccessTokenAsync(CancellationToken ct = default)
    {
        var result = await _app
            .AcquireTokenForClient(options.Scopes)
            .ExecuteAsync(ct);

        return result.AccessToken;
    }
}
