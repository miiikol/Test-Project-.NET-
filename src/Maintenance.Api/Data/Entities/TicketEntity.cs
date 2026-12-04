namespace Maintenance.Api.Data.Entities;

public sealed class TicketEntity
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Device { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public List<TicketStatusHistoryEntity> StatusHistory { get; set; } = [];
}
