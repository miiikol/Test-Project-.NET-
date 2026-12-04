using Maintenance.Api.Data.Entities;
using Maintenance.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Maintenance.Api.Data;

public static class DbSeeder
{
    /// <summary>
    /// 启动时自动应用迁移；空库写入 3 条工单及其状态历史。
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync(ct);

        if (await db.Tickets.AnyAsync(ct))
        {
            return;
        }

        var now = DateTime.UtcNow;

        var compressor = new TicketEntity
        {
            Title = "空压机异响",
            Device = "EQ-001",
            Status = TicketStatuses.Open,
            CreatedAt = now.AddHours(-5),
        };
        compressor.StatusHistory.Add(new TicketStatusHistoryEntity
        {
            FromStatus = string.Empty,
            ToStatus = TicketStatuses.Open,
            ChangedAt = compressor.CreatedAt,
        });

        var conveyor = new TicketEntity
        {
            Title = "传送带跑偏",
            Device = "EQ-007",
            Status = TicketStatuses.InProgress,
            CreatedAt = now.AddHours(-26),
        };
        conveyor.StatusHistory.Add(new TicketStatusHistoryEntity
        {
            FromStatus = string.Empty,
            ToStatus = TicketStatuses.Open,
            ChangedAt = conveyor.CreatedAt,
        });
        conveyor.StatusHistory.Add(new TicketStatusHistoryEntity
        {
            FromStatus = TicketStatuses.Open,
            ToStatus = TicketStatuses.InProgress,
            ChangedAt = conveyor.CreatedAt.AddHours(1),
        });

        var forklift = new TicketEntity
        {
            Title = "叉车电池告警",
            Device = "EQ-012",
            Status = TicketStatuses.Closed,
            CreatedAt = now.AddHours(-50),
        };
        forklift.StatusHistory.Add(new TicketStatusHistoryEntity
        {
            FromStatus = string.Empty,
            ToStatus = TicketStatuses.Open,
            ChangedAt = forklift.CreatedAt,
        });
        forklift.StatusHistory.Add(new TicketStatusHistoryEntity
        {
            FromStatus = TicketStatuses.Open,
            ToStatus = TicketStatuses.InProgress,
            ChangedAt = forklift.CreatedAt.AddHours(1),
        });
        forklift.StatusHistory.Add(new TicketStatusHistoryEntity
        {
            FromStatus = TicketStatuses.InProgress,
            ToStatus = TicketStatuses.Closed,
            ChangedAt = forklift.CreatedAt.AddHours(4),
        });

        db.Tickets.AddRange(compressor, conveyor, forklift);
        await db.SaveChangesAsync(ct);
    }
}
