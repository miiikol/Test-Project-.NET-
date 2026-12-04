using Maintenance.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Maintenance.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Ticket> Tickets => Set<Ticket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var ticket = modelBuilder.Entity<Ticket>();

        ticket.ToTable("Tickets");
        ticket.HasKey(t => t.Id);
        ticket.Property(t => t.Title).IsRequired().HasMaxLength(100);
        ticket.Property(t => t.Device).IsRequired().HasMaxLength(50);
        ticket.Property(t => t.Status).IsRequired().HasMaxLength(20);
        ticket.Property(t => t.CreatedAt).IsRequired();
    }
}
