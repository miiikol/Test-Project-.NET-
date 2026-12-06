using Maintenance.Api.Data;
using Maintenance.Api.Models;
using Maintenance.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Maintenance.Api.Tests.UnitTests;

public sealed class EfTicketServiceTests
{
    private static async Task<SqliteConnection> OpenConnectionAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    private static AppDbContext CreateDbContext(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    private static CreateTicketRequest Request(string title, string device) =>
        new() { Title = title, Device = device };

    [Fact]
    public async Task CreateAsync_PersistsTicketAndInitialHistory()
    {
        await using var connection = await OpenConnectionAsync();
        await using var db = CreateDbContext(connection);
        await db.Database.EnsureCreatedAsync();
        var service = new EfTicketService(db);

        var ticket = await service.CreateAsync(Request("Pump leak", "EQ-001"));

        Assert.True(ticket.Id > 0);
        Assert.Equal(TicketStatuses.Open, ticket.Status);
        Assert.Equal("Pump leak", ticket.Title);

        var history = await db.TicketStatusHistories.AsNoTracking()
            .SingleAsync(h => h.TicketId == ticket.Id);
        Assert.Equal(string.Empty, history.FromStatus);
        Assert.Equal(TicketStatuses.Open, history.ToStatus);
    }

    [Fact]
    public async Task CloseAsync_SetsClosedAndAppendsHistory()
    {
        await using var connection = await OpenConnectionAsync();
        await using var db = CreateDbContext(connection);
        await db.Database.EnsureCreatedAsync();
        var service = new EfTicketService(db);
        var ticket = await service.CreateAsync(Request("Belt misalign", "EQ-007"));

        var result = await service.CloseAsync(ticket.Id);

        Assert.Equal(TicketOperationStatus.Success, result.Status);
        Assert.Equal(TicketStatuses.Closed, result.Ticket!.Status);

        var history = await db.TicketStatusHistories.AsNoTracking()
            .Where(h => h.TicketId == ticket.Id)
            .ToListAsync();
        Assert.Contains(history, h => h.FromStatus == TicketStatuses.Open && h.ToStatus == TicketStatuses.Closed);
    }

    [Fact]
    public async Task CloseAsync_WhenAlreadyClosed_ReturnsConflict()
    {
        await using var connection = await OpenConnectionAsync();
        await using var db = CreateDbContext(connection);
        await db.Database.EnsureCreatedAsync();
        var service = new EfTicketService(db);
        var ticket = await service.CreateAsync(Request("Forklift battery", "EQ-012"));
        await service.CloseAsync(ticket.Id);

        var result = await service.CloseAsync(ticket.Id);

        Assert.Equal(TicketOperationStatus.Conflict, result.Status);
        Assert.Null(result.Ticket);
    }

    [Fact]
    public async Task UpdateAsync_WhenClosed_ReturnsConflict()
    {
        await using var connection = await OpenConnectionAsync();
        await using var db = CreateDbContext(connection);
        await db.Database.EnsureCreatedAsync();
        var service = new EfTicketService(db);
        var ticket = await service.CreateAsync(Request("Compressor noise", "EQ-001"));
        await service.CloseAsync(ticket.Id);

        var result = await service.UpdateAsync(
            ticket.Id,
            new UpdateTicketRequest { Title = "Compressor noise v2", Device = "EQ-001" });

        Assert.Equal(TicketOperationStatus.Conflict, result.Status);
        Assert.Contains("已关闭", result.Error);
    }

    [Fact]
    public async Task QueryAsync_FiltersByStatusAndKeyword_WithPaging()
    {
        await using var connection = await OpenConnectionAsync();
        await using var db = CreateDbContext(connection);
        await db.Database.EnsureCreatedAsync();
        var service = new EfTicketService(db);

        var first = await service.CreateAsync(Request("Pump leak A", "EQ-001"));
        var second = await service.CreateAsync(Request("Pump leak B", "EQ-002"));
        await service.CreateAsync(Request("Belt misalign", "EQ-007"));

        var page1 = await service.QueryAsync(TicketStatuses.Open, "Pump", page: 1, pageSize: 1);
        var page2 = await service.QueryAsync(TicketStatuses.Open, "Pump", page: 2, pageSize: 1);

        Assert.Equal(2, page1.Total);
        Assert.Single(page1.Items);
        Assert.Single(page2.Items);
        Assert.NotEqual(page1.Items[0].Id, page2.Items[0].Id);
        Assert.Contains(page1.Items[0].Id, new[] { first.Id, second.Id });

        var empty = await service.QueryAsync(TicketStatuses.Closed, keyword: null, page: 1, pageSize: 10);
        Assert.Equal(0, empty.Total);
        Assert.Empty(empty.Items);
    }
}
