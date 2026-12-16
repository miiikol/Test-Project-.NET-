namespace DataversePrototype.Services;

/// <summary>业务规则 / 权限 / 资源异常类型，映射到 HTTP 400 / 403 / 404 / 409。</summary>
public enum TicketRuleError
{
    Validation,
    Forbidden,
    NotFound,
    Conflict
}

public sealed class TicketRuleException(TicketRuleError kind, string message) : Exception(message)
{
    public TicketRuleError Kind { get; } = kind;
}
