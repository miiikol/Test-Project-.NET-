using Maintenance.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Maintenance.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<TicketEntity> Tickets => Set<TicketEntity>();

    public DbSet<TicketStatusHistoryEntity> TicketStatusHistories => Set<TicketStatusHistoryEntity>();

    public DbSet<UserEntity> Users => Set<UserEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var ticket = modelBuilder.Entity<TicketEntity>();
        ticket.ToTable("Tickets");
        ticket.HasKey(t => t.Id);
        ticket.Property(t => t.Title).IsRequired().HasMaxLength(100);
        ticket.Property(t => t.Device).IsRequired().HasMaxLength(50);
        ticket.Property(t => t.Status).IsRequired().HasMaxLength(20);
        ticket.Property(t => t.CreatedAt).IsRequired();
        // 列表按状态筛选、按创建时间排序，建立组合索引避免全表扫描。
        ticket.HasIndex(t => new { t.Status, t.CreatedAt });

        var history = modelBuilder.Entity<TicketStatusHistoryEntity>();
        history.ToTable("TicketStatusHistories");
        history.HasKey(h => h.Id);
        history.Property(h => h.FromStatus).IsRequired().HasMaxLength(20);
        history.Property(h => h.ToStatus).IsRequired().HasMaxLength(20);
        history.Property(h => h.ChangedAt).IsRequired();
        history.HasIndex(h => new { h.TicketId, h.ChangedAt });
        history.HasOne(h => h.Ticket)
            .WithMany(t => t.StatusHistory)
            .HasForeignKey(h => h.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        var user = modelBuilder.Entity<UserEntity>();
        user.ToTable("Users");
        user.HasKey(u => u.Id);
        user.Property(u => u.Username).IsRequired().HasMaxLength(50);
        user.HasIndex(u => u.Username).IsUnique();
        user.Property(u => u.PasswordHash).IsRequired().HasMaxLength(200);
        user.Property(u => u.Role).IsRequired().HasMaxLength(20);
        user.Property(u => u.CreatedAt).IsRequired();
    }
}
