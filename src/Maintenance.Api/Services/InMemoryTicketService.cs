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

    public IReadOnlyList<Ticket> Query(string? status)
    {
        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return _tickets.ToList();
            }

            var normalized = TicketStatuses.Normalize(status);
            return _tickets.Where(t => t.Status == normalized).ToList();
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
}
