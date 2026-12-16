using DataversePrototype.Contracts;
using DataversePrototype.Data;
using DataversePrototype.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DataversePrototype.Tests;

public sealed class ReliabilityTests
{
    // ---------- v2.2：重开审批策略 ----------

    [Fact]
    public async Task Reopen_HighTicket_CreatesNewPendingApproval_AndBlocksCloseUntilApproved()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket3 = test.Ticket(3); // High、Closed、无历史审批

        var reopened = await test.Service.ChangeStatusAsync(
            admin.Id, ticket3.Id, new ChangeStatusRequest(TicketStatus.Open));

        Assert.Equal(TicketStatus.Open, reopened.Ticket.Status);
        Assert.Null(reopened.Ticket.ClosedAt);
        Assert.True(reopened.Ticket.ApprovalRequired);
        var pending = Assert.Single(reopened.Approvals);
        Assert.Equal(ApprovalDecision.Pending, pending.Decision);
        Assert.Contains(reopened.History, h => h.Note.Contains("重新发起审批"));

        var blocked = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, ticket3.Id, new ChangeStatusRequest(TicketStatus.Closed)));
        Assert.Equal(TicketRuleError.Conflict, blocked.Kind);
        Assert.Equal("approval_pending", blocked.Code);
        Assert.Equal(TicketStatus.Open, test.Ticket(3).Status);

        await test.Service.DecideApprovalAsync(admin.Id, ticket3.Id, new DecideApprovalRequest(ApprovalDecision.Approved));
        var closed = await test.Service.ChangeStatusAsync(admin.Id, ticket3.Id, new ChangeStatusRequest(TicketStatus.Closed));
        Assert.Equal(TicketStatus.Closed, closed.Ticket.Status);
        Assert.NotNull(closed.Ticket.ClosedAt);
    }

    [Fact]
    public async Task Reopen_HighTicket_PreservesOldApproval_AndLatestPendingBlocksClose()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket7 = test.Ticket(7); // High + Open + Pending

        await test.Service.DecideApprovalAsync(admin.Id, ticket7.Id, new DecideApprovalRequest(ApprovalDecision.Approved));
        await test.Service.ChangeStatusAsync(admin.Id, ticket7.Id, new ChangeStatusRequest(TicketStatus.Closed));

        var reopened = await test.Service.ChangeStatusAsync(admin.Id, ticket7.Id, new ChangeStatusRequest(TicketStatus.Open));

        Assert.Equal(TicketStatus.Open, reopened.Ticket.Status);
        Assert.Null(reopened.Ticket.ClosedAt);
        Assert.True(reopened.Ticket.ApprovalRequired);
        Assert.Equal(2, reopened.Approvals.Count);
        Assert.Single(reopened.Approvals, a => a.Decision == ApprovalDecision.Approved);
        Assert.Single(reopened.Approvals, a => a.Decision == ApprovalDecision.Pending);

        var blocked = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, ticket7.Id, new ChangeStatusRequest(TicketStatus.Closed)));
        Assert.Equal("approval_pending", blocked.Code);

        await test.Service.DecideApprovalAsync(admin.Id, ticket7.Id, new DecideApprovalRequest(ApprovalDecision.Approved));
        var closed = await test.Service.ChangeStatusAsync(admin.Id, ticket7.Id, new ChangeStatusRequest(TicketStatus.Closed));
        Assert.Equal(TicketStatus.Closed, closed.Ticket.Status);
        // 旧 Approved 保留 + 重开产生的新 Pending（审批后为 Approved），共 2 条记录。
        Assert.Equal(2, closed.Approvals.Count);
        Assert.All(closed.Approvals, a => Assert.Equal(ApprovalDecision.Approved, a.Decision));
    }

    [Fact]
    public async Task Reopen_MediumTicket_DoesNotRequireApproval_AndCanCloseDirectly()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var admin = test.User("admin");
        var created = await test.Service.CreateAsync(
            engineer.Id, new CreateTicketRequest("中优重开测试", "EQ-601", TicketPriority.Medium));
        await test.Service.AssignAsync(engineer.Id, created.Ticket.Id, new AssignTicketRequest(engineer.Id));
        await test.Service.ChangeStatusAsync(engineer.Id, created.Ticket.Id, new ChangeStatusRequest(TicketStatus.InProgress));
        await test.Service.ChangeStatusAsync(admin.Id, created.Ticket.Id, new ChangeStatusRequest(TicketStatus.Closed));

        var reopened = await test.Service.ChangeStatusAsync(admin.Id, created.Ticket.Id, new ChangeStatusRequest(TicketStatus.Open));

        Assert.Equal(TicketStatus.Open, reopened.Ticket.Status);
        Assert.Null(reopened.Ticket.ClosedAt);
        Assert.False(reopened.Ticket.ApprovalRequired);
        Assert.Empty(reopened.Approvals);

        var closedAgain = await test.Service.ChangeStatusAsync(admin.Id, created.Ticket.Id, new ChangeStatusRequest(TicketStatus.Closed));
        Assert.Equal(TicketStatus.Closed, closedAgain.Ticket.Status);
        Assert.NotNull(closedAgain.Ticket.ClosedAt);
    }

    [Fact]
    public async Task Reopen_HighTicket_ToInProgressWithoutAssignee_IsRejectedByBr02()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var admin = test.User("admin");
        var created = await test.Service.CreateAsync(
            employee.Id, new CreateTicketRequest("无负责人重开", "EQ-602", TicketPriority.High));
        await test.Service.DecideApprovalAsync(admin.Id, created.Ticket.Id, new DecideApprovalRequest(ApprovalDecision.Approved));
        await test.Service.ChangeStatusAsync(admin.Id, created.Ticket.Id, new ChangeStatusRequest(TicketStatus.Closed));

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, created.Ticket.Id, new ChangeStatusRequest(TicketStatus.InProgress)));

        Assert.Equal(TicketRuleError.Validation, ex.Kind);
        Assert.Contains("BR-02", ex.Message);
        var stored = test.Ticket(created.Ticket.TicketNumber);
        Assert.Equal(TicketStatus.Closed, stored.Status);
        Assert.NotNull(stored.ClosedAt);
    }

    // ---------- v2.2：乐观并发 ----------

    [Fact]
    public async Task Update_WithStaleVersion_ReturnsConcurrencyConflict_AndDoesNotOverwrite()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var ticket1 = test.Ticket(1);
        var originalVersion = ticket1.Version;

        var updated = await test.Service.UpdateAsync(
            employee.Id, ticket1.Id, new UpdateTicketRequest(Title: "第一次修改", Version: originalVersion));
        Assert.Equal(originalVersion + 1, updated.Ticket.Version);
        Assert.Equal("第一次修改", updated.Ticket.Title);

        var stale = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.UpdateAsync(employee.Id, ticket1.Id, new UpdateTicketRequest(Title: "陈旧覆盖", Version: originalVersion)));

        Assert.Equal(TicketRuleError.Conflict, stale.Kind);
        Assert.Equal("concurrency_conflict", stale.Code);
        Assert.Equal("第一次修改", test.Ticket(1).Title);
        Assert.Equal(originalVersion + 1, test.Ticket(1).Version);
    }

    [Fact]
    public async Task ConcurrentUpdate_OnTwoDbContexts_ThrowsConcurrencyExceptionAndKeepsFirstWrite()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"dataverse-concurrency-test-{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<DataverseDbContext>()
                .UseSqlite($"Data Source={dbPath};Default Timeout=30")
                .Options;
            Guid ticketId;
            await using (var setup = new DataverseDbContext(options))
            {
                setup.Database.Migrate();
                PrototypeSeeder.Seed(setup);
                ticketId = setup.Tickets.AsNoTracking().Single(t => t.TicketNumber == 1).Id;
            }

            await using var ctx1 = new DataverseDbContext(options);
            await using var ctx2 = new DataverseDbContext(options);
            var ticket1 = await ctx1.Tickets.SingleAsync(t => t.Id == ticketId);
            var ticket2 = await ctx2.Tickets.SingleAsync(t => t.Id == ticketId);
            Assert.Equal(ticket1.Version, ticket2.Version);

            ticket1.Title = "上下文一修改";
            ticket1.Version++;
            await ctx1.SaveChangesAsync();

            ticket2.Title = "上下文二修改";
            ticket2.Version++;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());

            await using var verify = new DataverseDbContext(options);
            var stored = await verify.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticketId);
            Assert.Equal("上下文一修改", stored.Title);
            Assert.Equal(2, stored.Version);
        }
        finally
        {
            DeleteTempDatabase(dbPath);
        }
    }

    [Fact]
    public async Task ConcurrentCreates_DoNotDuplicateTicketNumbers()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"dataverse-ticketnumber-test-{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<DataverseDbContext>()
                .UseSqlite($"Data Source={dbPath};Default Timeout=30")
                .Options;
            Guid engineerId;
            await using (var setup = new DataverseDbContext(options))
            {
                setup.Database.Migrate();
                PrototypeSeeder.Seed(setup);
                engineerId = setup.Users.AsNoTracking().Single(u => u.EmployeeNo == "engineer").Id;
            }

            var tasks = Enumerable.Range(0, 4).Select(async i =>
            {
                await using var ctx = new DataverseDbContext(options);
                var service = new TicketService(ctx);
                var result = await service.CreateAsync(
                    engineerId,
                    new CreateTicketRequest($"并发创建 {i}", $"EQ-7{i:00}", TicketPriority.Medium));
                return result.Ticket.TicketNumber;
            }).ToArray();

            var numbers = await Task.WhenAll(tasks);

            Assert.Equal(4, numbers.Distinct().Count());
            Assert.Equal([9, 10, 11, 12], numbers.OrderBy(n => n).ToArray());

            await using var verify = new DataverseDbContext(options);
            Assert.Equal(12, await verify.Tickets.CountAsync());
            Assert.Equal(12, await verify.Tickets.Select(t => t.TicketNumber).Distinct().CountAsync());
        }
        finally
        {
            DeleteTempDatabase(dbPath);
        }
    }

    // ---------- v2.2：关闭 gate 细分错误码 ----------

    [Fact]
    public async Task Close_HighTicket_PendingAndRejected_ReturnSpecificCodes()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket1 = test.Ticket(1); // Pending

        var pending = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, ticket1.Id, new ChangeStatusRequest(TicketStatus.Closed)));
        Assert.Equal(TicketRuleError.Conflict, pending.Kind);
        Assert.Equal("approval_pending", pending.Code);

        var ticket5 = test.Ticket(5); // Pending -> Rejected
        await test.Service.DecideApprovalAsync(admin.Id, ticket5.Id, new DecideApprovalRequest(ApprovalDecision.Rejected));

        var rejected = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, ticket5.Id, new ChangeStatusRequest(TicketStatus.Closed)));
        Assert.Equal(TicketRuleError.Conflict, rejected.Kind);
        Assert.Equal("approval_rejected", rejected.Code);
    }

    [Fact]
    public async Task Close_ApprovalRequiredWithoutApprovalRecord_ReturnsApprovalMissingCode()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var employee = test.User("employee");
        var ticket = new MntTicket
        {
            TicketNumber = 99,
            Title = "缺失审批记录",
            Device = "EQ-999",
            Department = employee.Department,
            Status = TicketStatus.Open,
            Priority = TicketPriority.High,
            RequesterId = employee.Id,
            CreatedAt = DateTime.UtcNow,
            ApprovalRequired = true
        };
        test.Db.Tickets.Add(ticket);
        await test.Db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, ticket.Id, new ChangeStatusRequest(TicketStatus.Closed)));

        Assert.Equal(TicketRuleError.Conflict, ex.Kind);
        Assert.Equal("approval_missing", ex.Code);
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
