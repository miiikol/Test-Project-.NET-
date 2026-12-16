using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DataversePrototype.Tests;

/// <summary>每个 API 测试使用独立的临时 SQLite 文件，避免互相污染。</summary>
internal sealed class PrototypeApiFactory : WebApplicationFactory<Program>
{
    internal const string TestIssuer = "OpsDesk";

    internal const string TestAudience = "OpsDesk.Client";

    internal const string TestSigningKey = "opsdesk-test-signing-key-2026-12-16-at-least-32-chars";

    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"dataverse-prototype-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_dbPath}");
        // 测试专用签名密钥（非真实密钥），满足 JwtOptions >= 32 字符校验。
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
        builder.UseSetting("Jwt:Issuer", TestIssuer);
        builder.UseSetting("Jwt:Audience", TestAudience);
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
