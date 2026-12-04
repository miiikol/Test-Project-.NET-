using Maintenance.Api.Data;
using Maintenance.Api.Data.Entities;
using Maintenance.Api.Infrastructure;
using Maintenance.Api.Models;
using Maintenance.Api.Security;

namespace Maintenance.Api.Endpoints;

/// <summary>
/// 仅 Development 环境暴露的压测辅助接口。
/// </summary>
public static class DevEndpoints
{
    private const int MaxSeedCount = 200_000;

    public static IEndpointRouteBuilder MapDevEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/dev")
            .WithTags("Dev")
            .RequireAuthorization(Policies.AdminOnly);

        group.MapPost("/seed", SeedAsync)
            .WithName("DevSeed")
            .WithSummary("批量生成压测工单（仅 Development）")
            .WithDescription("向数据库批量写入指定数量的工单，用于验证分页查询性能。")
            .Produces(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        return app;
    }

    private static async Task<IResult> SeedAsync(
        int? count,
        AppDbContext db,
        HttpContext http,
        CancellationToken ct)
    {
        var total = count ?? 10_000;
        if (total < 1 || total > MaxSeedCount)
        {
            return Results.ValidationProblem(
                new Dictionary<string, string[]>
                {
                    ["count"] = [$"count 必须在 1 到 {MaxSeedCount} 之间"],
                },
                extensions: http.ProblemExtensions());
        }

        var now = DateTime.UtcNow;
        var statuses = TicketStatuses.All;
        const int batchSize = 2_000;

        for (var offset = 0; offset < total; offset += batchSize)
        {
            var size = Math.Min(batchSize, total - offset);
            var batch = new List<TicketEntity>(size);

            for (var i = 0; i < size; i++)
            {
                var index = offset + i;
                batch.Add(new TicketEntity
                {
                    Title = $"压测工单 {index + 1}",
                    Device = $"EQ-{index % 500:D3}",
                    Status = statuses[index % statuses.Count],
                    CreatedAt = now.AddSeconds(-index),
                });
            }

            db.Tickets.AddRange(batch);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        return Results.Ok(new { inserted = total });
    }
}
