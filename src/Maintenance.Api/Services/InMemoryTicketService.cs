using Maintenance.Api.Models;

namespace Maintenance.Api.Services;

public sealed class InMemoryTicketService : ITicketService
{
    private readonly object _gate = new();
    private readonly List<Ticket> _tickets;
    private int _nextId;

    public InMemoryTicketService()
    {
        var now = DateTime.UtcNow;
        _tickets =
        [
            new(1, "空压机异响", "EQ-001", TicketStatuses.Open, now.AddHours(-5)),
            new(2, "传送带跑偏", "EQ-007", TicketStatuses.InProgress, now.AddHours(-26)),
            new(3, "叉车电池告警", "EQ-012", TicketStatuses.Closed, now.AddHours(-50)),
        ];
        _nextId = 4;
    }

    public PagedResult<Ticket> Query(string? status, string? keyword, int page, int pageSize)
    {
        lock (_gate)
        {
            IEnumerable<Ticket> query = _tickets;

            if (!string.IsNullOrWhiteSpace(status))
            {
                var normalized = TicketStatuses.Normalize(status);
                query = query.Where(t => t.Status == normalized);
            }

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var trimmed = keyword.Trim();
                query = query.Where(t =>
                    t.Title.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                    t.Device.Contains(trimmed, StringComparison.OrdinalIgnoreCase));
            }

            var ordered = query.OrderByDescending(t => t.CreatedAt).ToList();
            var items = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

            return new PagedResult<Ticket>(items, ordered.Count, page, pageSize);
        }
    }

    public Ticket? GetById(int id)
    {
        lock (_gate)
        {
            return _tickets.FirstOrDefault(t => t.Id == id);
        }
    }

    public Ticket Create(CreateTicketRequest request)
    {
        lock (_gate)
        {
            var ticket = new Ticket(
                _nextId++,
                request.Title.Trim(),
                request.Device.Trim(),
                TicketStatuses.Open,
                DateTime.UtcNow);

            _tickets.Add(ticket);
            return ticket;
        }
    }

    public TicketOperationResult Update(int id, UpdateTicketRequest request)
    {
        lock (_gate)
        {
            var index = _tickets.FindIndex(t => t.Id == id);
            if (index < 0)
            {
                return TicketOperationResult.NotFound($"工单 {id} 不存在");
            }

            var current = _tickets[index];
            if (current.Status == TicketStatuses.Closed)
            {
                return TicketOperationResult.Conflict($"工单 {id} 已关闭，不能修改");
            }

            var updated = current with
            {
                Title = request.Title.Trim(),
                Device = request.Device.Trim(),
            };

            _tickets[index] = updated;
            return TicketOperationResult.Success(updated);
        }
    }

    public TicketOperationResult Close(int id)
    {
        lock (_gate)
        {
            var index = _tickets.FindIndex(t => t.Id == id);
            if (index < 0)
            {
                return TicketOperationResult.NotFound($"工单 {id} 不存在");
            }

            var current = _tickets[index];
            if (current.Status == TicketStatuses.Closed)
            {
                return TicketOperationResult.Conflict($"工单 {id} 已关闭，请勿重复关闭");
            }

            var closed = current with { Status = TicketStatuses.Closed };
            _tickets[index] = closed;
            return TicketOperationResult.Success(closed);
        }
    }
}
