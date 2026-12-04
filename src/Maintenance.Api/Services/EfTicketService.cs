using Maintenance.Api.Data;
using Maintenance.Api.Data.Entities;
using Maintenance.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Maintenance.Api.Services;

public sealed class EfTicketService(AppDbContext db) : ITicketService
{
    public async Task<PagedResult<Ticket>> QueryAsync(
        string? status,
        string? keyword,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        // AsNoTracking + 投影 + SQL 分页：只取需要的列，避免加载整表。
        var query = db.Tickets.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalized = TicketStatuses.Normalize(status);
            query = query.Where(t => t.Status == normalized);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var pattern = $"%{keyword.Trim()}%";
            query = query.Where(t =>
                EF.Functions.Like(t.Title, pattern) ||
                EF.Functions.Like(t.Device, pattern));
        }

        var total = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new Ticket(t.Id, t.Title, t.Device, t.Status, t.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<Ticket>(items, total, page, pageSize);
    }

    public async Task<Ticket?> GetByIdAsync(int id, CancellationToken ct = default) =>
        await db.Tickets
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new Ticket(t.Id, t.Title, t.Device, t.Status, t.CreatedAt))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<TicketStatusHistoryItem>?> GetHistoryAsync(int id, CancellationToken ct = default)
    {
        var exists = await db.Tickets.AsNoTracking().AnyAsync(t => t.Id == id, ct);
        if (!exists)
        {
            return null;
        }

        return await db.TicketStatusHistories
            .AsNoTracking()
            .Where(h => h.TicketId == id)
            .OrderBy(h => h.ChangedAt)
            .ThenBy(h => h.Id)
            .Select(h => new TicketStatusHistoryItem(h.Id, h.FromStatus, h.ToStatus, h.ChangedAt))
            .ToListAsync(ct);
    }

    public async Task<Ticket> CreateAsync(CreateTicketRequest request, CancellationToken ct = default)
    {
        var entity = new TicketEntity
        {
            Title = request.Title.Trim(),
            Device = request.Device.Trim(),
            Status = TicketStatuses.Open,
            CreatedAt = DateTime.UtcNow,
        };
        entity.StatusHistory.Add(new TicketStatusHistoryEntity
        {
            FromStatus = string.Empty,
            ToStatus = TicketStatuses.Open,
            ChangedAt = entity.CreatedAt,
        });

        db.Tickets.Add(entity);
        await db.SaveChangesAsync(ct);

        return Map(entity);
    }

    public async Task<TicketOperationResult> UpdateAsync(int id, UpdateTicketRequest request, CancellationToken ct = default)
    {
        var entity = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null)
        {
            return TicketOperationResult.NotFound($"工单 {id} 不存在");
        }

        if (entity.Status == TicketStatuses.Closed)
        {
            return TicketOperationResult.Conflict($"工单 {id} 已关闭，不能修改");
        }

        entity.Title = request.Title.Trim();
        entity.Device = request.Device.Trim();
        await db.SaveChangesAsync(ct);

        return TicketOperationResult.Success(Map(entity));
    }

    public async Task<TicketOperationResult> CloseAsync(int id, CancellationToken ct = default)
    {
        var entity = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (entity is null)
        {
            return TicketOperationResult.NotFound($"工单 {id} 不存在");
        }

        if (entity.Status == TicketStatuses.Closed)
        {
            return TicketOperationResult.Conflict($"工单 {id} 已关闭，请勿重复关闭");
        }

        var fromStatus = entity.Status;
        entity.Status = TicketStatuses.Closed;
        db.TicketStatusHistories.Add(new TicketStatusHistoryEntity
        {
            TicketId = entity.Id,
            FromStatus = fromStatus,
            ToStatus = TicketStatuses.Closed,
            ChangedAt = DateTime.UtcNow,
        });

        await db.SaveChangesAsync(ct);

        return TicketOperationResult.Success(Map(entity));
    }

    private static Ticket Map(TicketEntity entity) =>
        new(entity.Id, entity.Title, entity.Device, entity.Status, entity.CreatedAt);
}
