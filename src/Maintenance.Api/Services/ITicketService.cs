using Maintenance.Api.Models;

namespace Maintenance.Api.Services;

public interface ITicketService
{
    PagedResult<Ticket> Query(string? status, string? keyword, int page, int pageSize);

    Ticket? GetById(int id);

    Ticket Create(CreateTicketRequest request);

    TicketOperationResult Update(int id, UpdateTicketRequest request);

    TicketOperationResult Close(int id);
}
