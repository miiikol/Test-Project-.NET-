using Maintenance.Api.Data.Entities;
using Maintenance.Api.Models;
using Maintenance.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Maintenance.Api.Data;

public static class DbSeeder
{
    /// <summary>
    /// 启动时自动应用迁移；空库写入 3 条工单及其状态历史。
    /// Development 环境额外写入 employee / engineer / admin 三个测试账号。
    /// </summary>
    public static async Task InitializeAsync(
        IServiceProvider services,
        bool seedDevUsers,
        CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.MigrateAsync(ct);

        if (!await db.Tickets.AnyAsync(ct))
        {
            await SeedTicketsAsync(db, ct);
        }

        if (seedDevUsers)
        {
            await SeedDevUsersAsync(db, scope.ServiceProvider, ct);
        }
        else
        {
            await SeedBootstrapAdminAsync(db, scope.ServiceProvider, ct);
        }
    }

    private static async Task SeedTicketsAsync(AppDbContext db, CancellationToken ct)
    {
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

    private static async Task SeedDevUsersAsync(AppDbContext db, IServiceProvider services, CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct))
        {
            return;
        }

        var hasher = services.GetRequiredService<IPasswordHasher>();
        var now = DateTime.UtcNow;

        db.Users.AddRange(
            new UserEntity
            {
                Username = "employee",
                PasswordHash = hasher.Hash("Employee#123"),
                Role = Roles.Employee,
                CreatedAt = now,
            },
            new UserEntity
            {
                Username = "engineer",
                PasswordHash = hasher.Hash("Engineer#123"),
                Role = Roles.Engineer,
                CreatedAt = now,
            },
            new UserEntity
            {
                Username = "admin",
                PasswordHash = hasher.Hash("Admin#123"),
                Role = Roles.Admin,
                CreatedAt = now,
            });

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// 生产环境首次启动时，按配置创建一个初始管理员，避免只能用 Development 种子账号。
    /// 密码通过环境变量或密钥注入，日志中不输出密码。
    /// </summary>
    private static async Task SeedBootstrapAdminAsync(
        AppDbContext db,
        IServiceProvider services,
        CancellationToken ct)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>()
            .CreateLogger("Maintenance.Api.Data.DbSeeder");

        var username = configuration["Bootstrap:AdminUsername"];
        var password = configuration["Bootstrap:AdminPassword"];

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            if (!await db.Users.AnyAsync(ct))
            {
                logger.LogWarning(
                    "当前没有任何用户，且未配置 Bootstrap:AdminUsername / Bootstrap:AdminPassword，生产环境将无法登录。" +
                    "请通过环境变量 Bootstrap__AdminUsername 与 Bootstrap__AdminPassword（或容器密钥）提供初始管理员。");
            }

            return;
        }

        if (password.Length < 12)
        {
            logger.LogError("Bootstrap:AdminPassword 长度不足 12 个字符，已跳过初始管理员创建。");
            return;
        }

        if (await db.Users.AnyAsync(u => u.Username == username, ct))
        {
            return;
        }

        var hasher = services.GetRequiredService<IPasswordHasher>();
        db.Users.Add(new UserEntity
        {
            Username = username.Trim(),
            PasswordHash = hasher.Hash(password),
            Role = Roles.Admin,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "已创建初始管理员账号 {Username}，请登录后立即修改密码并移除 Bootstrap 配置。",
            username);
    }
}
