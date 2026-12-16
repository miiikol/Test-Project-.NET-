using System.Data;
using DataversePrototype.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DataversePrototype.Tests;

public sealed class MigrationTests
{
    [Fact]
    public async Task Migrate_OnEmptyDatabase_CreatesTablesIndexesConstraintsAndAllowsSeed()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"dataverse-migration-test-{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<DataverseDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;

            await using (var db = new DataverseDbContext(options))
            {
                Assert.NotEmpty(db.Database.GetMigrations());

                await db.Database.MigrateAsync();
                Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());

                // 四张表
                var tables = (await QueryRowsAsync(db, "SELECT name FROM sqlite_master WHERE type='table' AND name LIKE 'mnt_%' ORDER BY name"))
                    .Select(r => r[0])
                    .ToList();
                Assert.Equal(["mnt_Approval", "mnt_Ticket", "mnt_TicketHistory", "mnt_User"], tables);

                // 唯一索引：mnt_User.mnt_EmployeeNo / mnt_Ticket.mnt_TicketNumber
                var userIndexes = await QueryRowsAsync(db, "PRAGMA index_list('mnt_User')");
                Assert.Contains(userIndexes, r => r[1] == "IX_mnt_User_mnt_EmployeeNo" && r[2] == "1");
                var ticketIndexes = await QueryRowsAsync(db, "PRAGMA index_list('mnt_Ticket')");
                Assert.Contains(ticketIndexes, r => r[1] == "IX_mnt_Ticket_mnt_TicketNumber" && r[2] == "1");

                // 乐观并发版本列
                var ticketColumns = await QueryRowsAsync(db, "PRAGMA table_info('mnt_Ticket')");
                Assert.Contains(ticketColumns, r => r[1] == "mnt_Version");

                // Week19：JWT 登录密码哈希列
                var userColumns = await QueryRowsAsync(db, "PRAGMA table_info('mnt_User')");
                Assert.Contains(userColumns, r => r[1] == "mnt_PasswordHash");

                // 外键删除行为：Requester Restrict、Assignee SetNull、History/Approval Restrict
                var ticketFks = await QueryRowsAsync(db, "PRAGMA foreign_key_list('mnt_Ticket')");
                Assert.Contains(ticketFks, r => r[2] == "mnt_User" && r[3] == "mnt_RequesterId" && (r[6] == "RESTRICT" || r[6] == "NO ACTION"));
                Assert.Contains(ticketFks, r => r[2] == "mnt_User" && r[3] == "mnt_AssigneeId" && r[6] == "SET NULL");

                var historyFks = await QueryRowsAsync(db, "PRAGMA foreign_key_list('mnt_TicketHistory')");
                Assert.Contains(historyFks, r => r[2] == "mnt_Ticket" && (r[6] == "RESTRICT" || r[6] == "NO ACTION"));

                var approvalFks = await QueryRowsAsync(db, "PRAGMA foreign_key_list('mnt_Approval')");
                Assert.Contains(approvalFks, r => r[2] == "mnt_Ticket" && (r[6] == "RESTRICT" || r[6] == "NO ACTION"));
                Assert.Contains(approvalFks, r => r[2] == "mnt_User" && (r[6] == "RESTRICT" || r[6] == "NO ACTION"));

                // 迁移后的空库可直接写入种子
                PrototypeSeeder.Seed(db);
                Assert.Equal(3, await db.Users.CountAsync());
                Assert.Equal(8, await db.Tickets.CountAsync());
                Assert.Equal(3, await db.Approvals.CountAsync());
                Assert.All(await db.Users.ToListAsync(), u => Assert.StartsWith("PBKDF2$", u.PasswordHash));
            }
        }
        finally
        {
            DeleteTempDatabase(dbPath);
        }
    }

    private static async Task<List<string[]>> QueryRowsAsync(DataverseDbContext db, string sql)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var rows = new List<string[]>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var values = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
            {
                values[i] = reader.IsDBNull(i) ? string.Empty : reader.GetValue(i)?.ToString() ?? string.Empty;
            }

            rows.Add(values);
        }

        return rows;
    }

    private static void DeleteTempDatabase(string dbPath)
    {
        foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
        {
            var path = dbPath + suffix;
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // 临时文件清理失败不影响测试结果。
            }
        }
    }
}
