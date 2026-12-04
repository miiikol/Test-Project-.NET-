namespace Maintenance.Api.Models;

public enum TicketOperationStatus
{
    Success,
    NotFound,
    Conflict,
}

public sealed record TicketOperationResult(TicketOperationStatus Status, Ticket? Ticket = null, string? Error = null)
{
    public static TicketOperationResult Success(Ticket ticket) => new(TicketOperationStatus.Success, ticket);

    public static TicketOperationResult NotFound(string error) => new(TicketOperationStatus.NotFound, Error: error);

    public static TicketOperationResult Conflict(string error) => new(TicketOperationStatus.Conflict, Error: error);
}
