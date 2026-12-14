namespace Maintenance.Api.Graph;

/// <summary>
/// Microsoft Graph 集成配置。默认 <see cref="Enabled"/> 为 false，
/// 无租户时不发起任何 Graph 请求，由 NoOp 实现兜底。
/// </summary>
public sealed class GraphOptions
{
    public const string SectionName = "Graph";

    public bool Enabled { get; set; }

    public string TenantId { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>发送邮件的用户（UPN 或 object id），对应 /users/{id}/sendMail。</summary>
    public string MailSenderUserId { get; set; } = string.Empty;

    /// <summary>工单通知收件人邮箱。</summary>
    public string MailRecipient { get; set; } = string.Empty;

    /// <summary>创建日历事件的用户；留空时复用 <see cref="MailSenderUserId"/>。</summary>
    public string CalendarUserId { get; set; } = string.Empty;

    /// <summary>Graph 日历要求的时区标识，国内默认 China Standard Time。</summary>
    public string TimeZoneId { get; set; } = "China Standard Time";

    public int EventDurationMinutes { get; set; } = 30;

    public string[] Scopes { get; set; } = ["https://graph.microsoft.com/.default"];

    /// <summary>Graph 变更通知回调地址，必须是公网 HTTPS。</summary>
    public string WebhookUrl { get; set; } = string.Empty;

    /// <summary>订阅与通知共用的校验串，生产环境必须为非空随机值。</summary>
    public string WebhookClientState { get; set; } = string.Empty;

    public int SubscriptionMinutes { get; set; } = 60;

    /// <summary>续订检查间隔（分钟），托管服务按此周期尝试续订。</summary>
    public int SubscriptionRenewCheckMinutes { get; set; } = 5;

    public int MaxSubscriptions { get; set; } = 1;

    public string[] SubscriptionChangeTypes { get; set; } = ["created", "updated"];

    public string EventSubscriptionResource => $"users/{MailSenderUserId}/events";

    public string EffectiveCalendarUserId =>
        string.IsNullOrWhiteSpace(CalendarUserId) ? MailSenderUserId : CalendarUserId;

    public bool HasRequiredConfiguration =>
        !string.IsNullOrWhiteSpace(TenantId)
        && !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(ClientSecret)
        && !string.IsNullOrWhiteSpace(MailSenderUserId)
        && !string.IsNullOrWhiteSpace(MailRecipient)
        // 启用 Graph 即启用变更通知，因此 webhook 校验配置必须齐全，webhook 端才能 fail-closed。
        && !string.IsNullOrWhiteSpace(WebhookUrl)
        && !string.IsNullOrWhiteSpace(WebhookClientState);
}
