namespace TicketBot.Options;

public sealed class TicketBotOptions
{
    public const string SectionName = "TicketBot";

    /// <summary>Maintenance.Api 基地址。</summary>
    public string ApiBaseUrl { get; set; } = "http://localhost:18080";

    /// <summary>调用 API 的演示账号（本地 anonymous Playground 使用，不用于生产）。</summary>
    public string Username { get; set; } = "employee";

    public string Password { get; set; } = "Employee#123";

    /// <summary>「打开工单」按钮地址模板，{id} 会被替换成工单号。</summary>
    /// <remarks>默认指向 Teams Tab（带 ?ticket= 参数），点击后由 Tab 定位工单，避免直接打开需要鉴权的 API JSON。</remarks>
    public string TicketOpenUrlTemplate { get; set; } = "http://localhost:5173/?ticket={id}";

    /// <summary>Bot 的 App ID；anonymous Playground 为空，真实 Teams 渠道需填 Entra 应用 ID。</summary>
    public string AppId { get; set; } = string.Empty;

    public ProactiveOptions Proactive { get; set; } = new();
}

public sealed class ProactiveOptions
{
    /// <summary>默认关闭，避免本地演示时自动向会话推送消息。</summary>
    public bool Enabled { get; set; }

    public int ScanIntervalMinutes { get; set; } = 5;

    /// <summary>工单创建超过多少分钟仍未关闭视为超时。</summary>
    public int StaleAfterMinutes { get; set; } = 60;
}
