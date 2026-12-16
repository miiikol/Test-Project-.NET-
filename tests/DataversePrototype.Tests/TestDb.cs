using DataversePrototype.Data;
using DataversePrototype.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DataversePrototype.Tests;

/// <summary>每个测试独立的 SQLite 内存库：EnsureCreated + 写入与生产原型一致的种子。</summary>
internal sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection;

    public DataverseDbContext Db { get; }

    public TicketService Service { get; }

    public TestDb()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<DataverseDbContext>().UseSqlite(_connection).Options;
        Db = new DataverseDbContext(options);
        Db.Database.EnsureCreated();
        PrototypeSeeder.Seed(Db);
        Service = new TicketService(Db);
    }

    public MntUser User(string employeeNo) =>
        Db.Users.AsNoTracking().Single(u => u.EmployeeNo == employeeNo);

    public MntTicket Ticket(int ticketNumber) =>
        Db.Tickets.AsNoTracking().Single(t => t.TicketNumber == ticketNumber);

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }
}
