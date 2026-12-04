using Maintenance.Api.Models;

namespace Maintenance.Api.Services;

public interface ITicketService
{
    Task<PagedResult<Ticket>> QueryAsync(
        string? status,
        string? keyword,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<Ticket?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<TicketStatusHistoryItem>?> GetHistoryAsync(int id, CancellationToken ct = default);

    Task<Ticket> CreateAsync(CreateTicketRequest request, CancellationToken ct = default);

    Task<TicketOperationResult> UpdateAsync(int id, UpdateTicketRequest request, CancellationToken ct = default);

    Task<TicketOperationResult> CloseAsync(int id, CancellationToken ct = default);
}
