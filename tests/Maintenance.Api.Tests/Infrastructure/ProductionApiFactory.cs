using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Maintenance.Api.Tests.Infrastructure;

/// <summary>
/// 以 Production 环境启动，用于验证 Dev 端点不可见、Bootstrap 管理员可用。
/// </summary>
public sealed class ProductionApiFactory : ApiFactory
{
    public const string AdminUser = "bootstrap-admin";
    public const string AdminPassword = "Bootstrap#Pass123";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.UseEnvironment(Environments.Production);

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Bootstrap:AdminUsername"] = AdminUser,
                ["Bootstrap:AdminPassword"] = AdminPassword,
                ["Seed:DemoUsers"] = "false",
                ["HttpsRedirection:Enabled"] = "false",
            });
        });
    }
}
