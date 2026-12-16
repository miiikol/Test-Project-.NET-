using DataversePrototype.Data;
using DataversePrototype.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DataversePrototype.Tests;

/// <summary>每个测试独立的 SQLite 内存库：执行 EF Core 迁移 + 写入与生产原型一致的种子。</summary>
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
        // 与生产启动一致：通过 EF Core 迁移建库，确保迁移文件本身也被每个测试验证。
        Db.Database.Migrate();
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
