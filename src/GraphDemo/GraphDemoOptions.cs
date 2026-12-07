namespace GraphDemo;

/// <summary>
/// GraphDemo 运行参数；配置通过命令行或环境变量提供，密钥不进入仓库。
/// </summary>
public sealed record GraphDemoOptions
{
    public const string DelegatedMode = "delegated";
    public const string ApplicationMode = "application";

    public string Mode { get; init; } = DelegatedMode;

    public string TenantId { get; init; } = string.Empty;

    public string ClientId { get; init; } = string.Empty;

    public string? ClientSecret { get; init; }

    public string[] Scopes { get; init; } = ["User.Read"];

    public bool UseDeviceCode { get; init; }

    public bool ShowHelp { get; init; }

    /// <summary>
    /// 解析命令行与环境变量。environment 参数仅用于测试注入，生产运行时读取进程环境变量。
    /// </summary>
    public static GraphDemoOptions Parse(
        string[] args,
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        string? GetEnv(string name) => environment is null
            ? Environment.GetEnvironmentVariable(name)
            : environment.TryGetValue(name, out var value) ? value : null;

        var mode = (GetArg(args, "--mode") ?? GetEnv("GraphDemo__Mode") ?? DelegatedMode)
            .Trim()
            .ToLowerInvariant();

        var useDeviceCode =
            args.Contains("--device-code", StringComparer.OrdinalIgnoreCase) ||
            string.Equals(GetEnv("GraphDemo__UseDeviceCode"), "true", StringComparison.OrdinalIgnoreCase);

        return new GraphDemoOptions
        {
            Mode = mode,
            TenantId = GetArg(args, "--tenant-id") ?? GetEnv("GraphDemo__TenantId") ?? string.Empty,
            ClientId = GetArg(args, "--client-id") ?? GetEnv("GraphDemo__ClientId") ?? string.Empty,
            ClientSecret = GetArg(args, "--client-secret") ?? GetEnv("GraphDemo__ClientSecret"),
            Scopes = ParseScopes(GetEnv("GraphDemo__Scopes"), mode),
            UseDeviceCode = useDeviceCode,
            ShowHelp = args.Any(a => a is "--help" or "-h"),
        };
    }

    public bool TryValidate(out string error)
    {
        if (ShowHelp)
        {
            error = string.Empty;
            return true;
        }

        if (Mode is not (DelegatedMode or ApplicationMode))
        {
            error = $"不支持的 mode：{Mode}，可选 {DelegatedMode} 或 {ApplicationMode}。";
            return false;
        }

        if (string.IsNullOrWhiteSpace(TenantId) || string.IsNullOrWhiteSpace(ClientId))
        {
            error = "缺少 GraphDemo__TenantId 或 GraphDemo__ClientId。";
            return false;
        }

        if (Mode == ApplicationMode && string.IsNullOrWhiteSpace(ClientSecret))
        {
            error = "application 模式需要 GraphDemo__ClientSecret。";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static string Usage => """
        GraphDemo - Microsoft Graph 认证与连通性冒烟

        用法:
          dotnet run --project src/GraphDemo -- --mode delegated
          dotnet run --project src/GraphDemo -- --mode application

        环境变量:
          GraphDemo__TenantId       租户 ID（必填）
          GraphDemo__ClientId       应用 Client ID（必填）
          GraphDemo__ClientSecret   application 模式必填
          GraphDemo__Scopes         空格或逗号分隔；默认 delegated=User.Read、application=.default
          GraphDemo__UseDeviceCode  true 时 delegated 使用设备码流程

        说明:
          - delegated 调用 GET /me，需要用户登录与 User.Read
          - application 调用 GET /users?$top=5，需要 User.Read.All 与管理员同意
          - 无租户时运行 dotnet test tests/GraphDemo.Tests（mock，不需要用户）
        """;

    private static string[] ParseScopes(string? value, string mode)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            return value.Split(
                [' ', ',', ';'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        return mode == ApplicationMode
            ? ["https://graph.microsoft.com/.default"]
            : ["User.Read"];
    }

    private static string? GetArg(string[] args, string name)
    {
        var index = Array.FindIndex(
            args,
            a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
