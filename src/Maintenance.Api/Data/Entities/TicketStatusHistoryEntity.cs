namespace Maintenance.Api.Data.Entities;

public sealed class TicketStatusHistoryEntity
{
    public int Id { get; set; }

    public int TicketId { get; set; }

    /// <summary>变更前状态；创建工单时为空字符串。</summary>
    public string FromStatus { get; set; } = string.Empty;

    public string ToStatus { get; set; } = string.Empty;

    public DateTime ChangedAt { get; set; }

    public TicketEntity? Ticket { get; set; }
}
