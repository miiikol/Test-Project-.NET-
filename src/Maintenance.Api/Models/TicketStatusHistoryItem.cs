namespace Maintenance.Api.Models;

public sealed record TicketStatusHistoryItem(int Id, string FromStatus, string ToStatus, DateTime ChangedAt);
