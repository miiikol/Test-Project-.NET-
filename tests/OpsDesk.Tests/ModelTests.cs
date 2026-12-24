using OpsDesk.Api.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace OpsDesk.Tests;

public sealed class ModelTests
{
    [Fact]
    public void Model_UsesMntTableNamesAndExpectedDeleteBehaviors()
    {
        using var test = new TestDb();
        var model = test.Db.Model;

        Assert.Equal("mnt_User", model.FindEntityType(typeof(MntUser))!.GetTableName());
        Assert.Equal("mnt_Ticket", model.FindEntityType(typeof(MntTicket))!.GetTableName());
        Assert.Equal("mnt_TicketHistory", model.FindEntityType(typeof(MntTicketHistory))!.GetTableName());
        Assert.Equal("mnt_Approval", model.FindEntityType(typeof(MntApproval))!.GetTableName());

        // 两个 User → Ticket 外键：Requester 必填 Restrict，Assignee 可选 SetNull（Remove Link 近似）。
        var ticketEntity = model.FindEntityType(typeof(MntTicket))!;
        var userForeignKeys = ticketEntity.GetForeignKeys()
            .Where(fk => fk.PrincipalEntityType.ClrType == typeof(MntUser))
            .ToList();
        Assert.Equal(2, userForeignKeys.Count);

        var requesterFk = userForeignKeys.Single(fk => fk.Properties.Single().Name == nameof(MntTicket.RequesterId));
        Assert.Equal(DeleteBehavior.Restrict, requesterFk.DeleteBehavior);
        Assert.True(requesterFk.Properties.Single().IsNullable == false);

        var assigneeFk = userForeignKeys.Single(fk => fk.Properties.Single().Name == nameof(MntTicket.AssigneeId));
        Assert.Equal(DeleteBehavior.SetNull, assigneeFk.DeleteBehavior);
        Assert.True(assigneeFk.Properties.Single().IsNullable);

        // 历史 / 审批保护审计轨迹：Ticket 外键 Restrict；审批人 Restrict。
        var historyEntity = model.FindEntityType(typeof(MntTicketHistory))!;
        var historyTicketFk = historyEntity.GetForeignKeys()
            .Single(fk => fk.PrincipalEntityType.ClrType == typeof(MntTicket));
        Assert.Equal(DeleteBehavior.Restrict, historyTicketFk.DeleteBehavior);

        var approvalEntity = model.FindEntityType(typeof(MntApproval))!;
        Assert.Equal(
            DeleteBehavior.Restrict,
            approvalEntity.GetForeignKeys().Single(fk => fk.PrincipalEntityType.ClrType == typeof(MntTicket)).DeleteBehavior);
        Assert.Equal(
            DeleteBehavior.Restrict,
            approvalEntity.GetForeignKeys().Single(fk => fk.PrincipalEntityType.ClrType == typeof(MntUser)).DeleteBehavior);
    }

    [Fact]
    public void Seed_WritesEightUsersEightTicketsAndThreePendingApprovals()
    {
        using var test = new TestDb();
        var db = test.Db;

        var users = db.Users.AsNoTracking().OrderBy(u => u.EmployeeNo).ToList();
        Assert.Equal(8, users.Count);
        Assert.Equal(
            ["admin", "admin2", "employee", "employee2", "employee3", "engineer", "engineer2", "engineer3"],
            users.Select(u => u.EmployeeNo).ToArray());
        Assert.Equal(2, users.Count(u => u.Role == UserRole.Admin));
        Assert.Equal(3, users.Count(u => u.Role == UserRole.Engineer));
        Assert.Equal(3, users.Count(u => u.Role == UserRole.Employee));
        Assert.Equal(UserRole.Admin, users.Single(u => u.EmployeeNo == "admin").Role);
        Assert.Equal(UserRole.Admin, users.Single(u => u.EmployeeNo == "admin2").Role);
        Assert.Equal(UserRole.Engineer, users.Single(u => u.EmployeeNo == "engineer").Role);
        Assert.Equal(UserRole.Employee, users.Single(u => u.EmployeeNo == "employee").Role);

        // v2.1 部门（BU 近似）：多角色 × 多部门（Facility / Production / Logistics）。
        Assert.Equal("Production", users.Single(u => u.EmployeeNo == "employee").Department);
        Assert.Equal("Logistics", users.Single(u => u.EmployeeNo == "employee2").Department);
        Assert.Equal("Facility", users.Single(u => u.EmployeeNo == "employee3").Department);
        Assert.Equal("Facility", users.Single(u => u.EmployeeNo == "engineer").Department);
        Assert.Equal("Production", users.Single(u => u.EmployeeNo == "engineer2").Department);
        Assert.Equal("Logistics", users.Single(u => u.EmployeeNo == "engineer3").Department);
        Assert.Equal("Facility", users.Single(u => u.EmployeeNo == "admin").Department);
        Assert.Equal("Production", users.Single(u => u.EmployeeNo == "admin2").Department);
        // Week19：种子账号带 PBKDF2 密码哈希，EmployeeNo 即登录名。
        Assert.All(users, u => Assert.StartsWith("PBKDF2$", u.PasswordHash));

        var tickets = db.Tickets.AsNoTracking().OrderBy(t => t.TicketNumber).ToList();
        Assert.Equal(8, tickets.Count);
        Assert.Equal(Enumerable.Range(1, 8), tickets.Select(t => t.TicketNumber));

        // v2.1：工单归属部门在创建时取报修人部门，后续报修人部门变化不影响工单部门。
        var departmentByUser = users.ToDictionary(u => u.Id, u => u.Department);
        Assert.All(tickets, t => Assert.Equal(departmentByUser[t.RequesterId], t.Department));

        // High + Open：#1、#5、#7 需要审批，各有 1 条 Pending 记录。
        var approvalRequired = tickets.Where(t => t.ApprovalRequired).Select(t => t.TicketNumber).ToArray();
        Assert.Equal([1, 5, 7], approvalRequired);
        var approvals = db.Approvals.AsNoTracking().ToList();
        Assert.Equal(3, approvals.Count);
        Assert.All(approvals, a => Assert.Equal(ApprovalDecision.Pending, a.Decision));
        Assert.Equal(
            approvalRequired.Order(),
            approvals.Select(a => tickets.Single(t => t.Id == a.TicketId).TicketNumber).Order());

        // InProgress 必填 Assignee（BR-02）；Closed 必有 ClosedAt（BR-01）。
        Assert.All(tickets.Where(t => t.Status == TicketStatus.InProgress), t => Assert.NotNull(t.AssigneeId));
        Assert.All(tickets.Where(t => t.Status == TicketStatus.Closed), t => Assert.NotNull(t.ClosedAt));

        // 历史记录：每条工单至少有 Created 记录。
        var histories = db.Histories.AsNoTracking().ToList();
        Assert.Equal(8, histories.Count(h => h.Action == HistoryAction.Created));
    }
}
