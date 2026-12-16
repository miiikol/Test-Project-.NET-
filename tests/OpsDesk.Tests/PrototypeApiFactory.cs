using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace OpsDesk.Tests;

/// <summary>每个 API 测试使用独立的临时 SQLite 文件，避免互相污染。</summary>
internal sealed class PrototypeApiFactory : WebApplicationFactory<Program>
{
    internal const string TestIssuer = "OpsDesk";

    internal const string TestAudience = "OpsDesk.Client";

    internal const string TestSigningKey = "opsdesk-test-signing-key-2026-12-16-at-least-32-chars";

    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"opsdesk-test-{Guid.NewGuid():N}.db");
    private readonly string _environment;
    private readonly IReadOnlyDictionary<string, string?> _settings;

    internal PrototypeApiFactory(
        string environment = "Development",
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        _environment = environment;
        _settings = settings ?? new Dictionary<string, string?>();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath}");
        // 测试专用签名密钥（非真实密钥），满足 JwtOptions >= 32 字符校验。
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
        builder.UseSetting("Jwt:Issuer", TestIssuer);
        builder.UseSetting("Jwt:Audience", TestAudience);
        foreach (var (key, value) in _settings)
        {
            if (value is not null)
            {
                builder.UseSetting(key, value);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
        {
            return;
        }

        foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
        {
            var path = _dbPath + suffix;
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // 临时文件清理失败不影响测试结果。
            }
        }
    }
}
