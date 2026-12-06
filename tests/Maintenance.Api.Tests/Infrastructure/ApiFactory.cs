using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Maintenance.Api.Tests.Infrastructure;

/// <summary>
/// 每个实例使用独立的 SQLite 临时库，测试结束后自动删除。
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"maintenance-tests-{Guid.NewGuid():N}.db");

    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private readonly Dictionary<string, string> _tokens = new(StringComparer.OrdinalIgnoreCase);

    public string DatabasePath => _databasePath;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = $"Data Source={_databasePath};Pooling=False",
                ["Jwt:SigningKey"] = "test-signing-key-0123456789-0123456789-0123456789",
                ["Jwt:Issuer"] = "Maintenance.Api",
                ["Jwt:Audience"] = "Maintenance.Api.Client",
                ["Jwt:ExpiryMinutes"] = "60",
                ["Logging:LogLevel:Default"] = "Warning",
                ["Logging:LogLevel:Microsoft.AspNetCore"] = "Warning",
            });
        });
    }

    /// <summary>
    /// 返回携带 Bearer Token 的客户端；同一用户名只登录一次，避免触发登录限流。
    /// </summary>
    public async Task<HttpClient> CreateClientAsAsync(string username, string password)
    {
        var token = await GetTokenAsync(username, password);
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task<string> GetTokenAsync(string username, string password)
    {
        await _tokenLock.WaitAsync();
        try
        {
            if (_tokens.TryGetValue(username, out var existing))
            {
                return existing;
            }

            using var client = CreateClient();
            var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
            response.EnsureSuccessStatusCode();

            var payload = await response.Content.ReadFromJsonAsync<LoginPayload>();
            var token = payload?.AccessToken ?? throw new InvalidOperationException("登录响应缺少 accessToken");

            _tokens[username] = token;
            return token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
        {
            var path = _databasePath + suffix;
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // 测试进程偶发占用时忽略清理失败，不影响测试结果。
            }
        }
    }

    private sealed record LoginPayload(string AccessToken);
}
