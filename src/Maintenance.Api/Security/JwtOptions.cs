namespace Maintenance.Api.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "Maintenance.Api";

    public string Audience { get; set; } = "Maintenance.Api.Client";

    /// <summary>签名密钥，必须通过 User Secrets 或环境变量 Jwt__SigningKey 提供。</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int ExpiryMinutes { get; set; } = 60;
}
