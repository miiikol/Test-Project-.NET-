using Maintenance.Api.Models;

namespace Maintenance.Api.Services;

public interface ITicketService
{
    IReadOnlyList<Ticket> Query(string? status);

    Ticket? GetById(int id);

    Ticket Create(CreateTicketRequest request);
}
