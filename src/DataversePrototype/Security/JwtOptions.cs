namespace DataversePrototype.Security;

/// <summary>OpsDesk JWT 配置：签名密钥只来自 User Secrets 或环境变量 Jwt__SigningKey，不提交仓库。</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "OpsDesk";

    public string Audience { get; set; } = "OpsDesk.Client";

    /// <summary>签名密钥（至少 32 个字符），必须通过 User Secrets 或环境变量提供。</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int ExpiryMinutes { get; set; } = 60;
}
