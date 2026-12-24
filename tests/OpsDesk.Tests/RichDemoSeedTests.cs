using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Api.Contracts;
using OpsDesk.Api.Data;
using Xunit;

namespace OpsDesk.Tests;

/// <summary>
/// Week24 丰富演示档（Seed:DemoProfile=rich）：在基础 8 条工单上追加 #9–#24（16 条跨部门工单），
/// 覆盖多管理员 / 多工程师 / 多员工与 Pending / Approved / Rejected 审批状态；
/// 基础档（默认）仍保持 8 条工单，供 PAD 对账、E2E 与演示视频使用。
/// </summary>
public sealed class RichDemoSeedTests
{
    [Fact]
    public void RichDemo_AddsSixteenTicketsAcrossDepartmentsAndApprovalStates()
    {
        using var test = new TestDb();
        PrototypeSeeder.SeedRichDemo(test.Db);

        var tickets = test.Db.Tickets.AsNoTracking().OrderBy(t => t.TicketNumber).ToList();
        Assert.Equal(24, tickets.Count);
        Assert.Equal(Enumerable.Range(1, 24), tickets.Select(t => t.TicketNumber));

        // 状态：Open 10 / InProgress 6 / Closed 8；优先级：High 12 / Medium 7 / Low 5。
        Assert.Equal(10, tickets.Count(t => t.Status == TicketStatus.Open));
        Assert.Equal(6, tickets.Count(t => t.Status == TicketStatus.InProgress));
        Assert.Equal(8, tickets.Count(t => t.Status == TicketStatus.Closed));
        Assert.Equal(12, tickets.Count(t => t.Priority == TicketPriority.High));
        Assert.Equal(7, tickets.Count(t => t.Priority == TicketPriority.Medium));
        Assert.Equal(5, tickets.Count(t => t.Priority == TicketPriority.Low));

        // 部门：Facility 9 / Production 10 / Logistics 5；工单部门与报修人部门一致。
        Assert.Equal(9, tickets.Count(t => t.Department == "Facility"));
        Assert.Equal(10, tickets.Count(t => t.Department == "Production"));
        Assert.Equal(5, tickets.Count(t => t.Department == "Logistics"));
        var departmentByUser = test.Db.Users.AsNoTracking().ToDictionary(u => u.Id, u => u.Department);
        Assert.All(tickets, t => Assert.Equal(departmentByUser[t.RequesterId], t.Department));

        // 审批：基础 3 条 Pending + 丰富档 3 Pending / 4 Approved / 1 Rejected = 11 条。
        var approvals = test.Db.Approvals.AsNoTracking().ToList();
        Assert.Equal(11, approvals.Count);
        Assert.Equal(6, approvals.Count(a => a.Decision == ApprovalDecision.Pending));
        Assert.Equal(4, approvals.Count(a => a.Decision == ApprovalDecision.Approved));
        Assert.Equal(1, approvals.Count(a => a.Decision == ApprovalDecision.Rejected));

        var richTickets = tickets.Where(t => t.TicketNumber > PrototypeSeeder.BaseTicketCount).ToList();
        foreach (var ticket in richTickets)
        {
            var ticketApprovals = approvals.Where(a => a.TicketId == ticket.Id).ToList();
            if (ticket.Priority == TicketPriority.High)
            {
                Assert.True(ticket.ApprovalRequired);
                Assert.Single(ticketApprovals);
            }
            else
            {
                Assert.False(ticket.ApprovalRequired);
                Assert.Empty(ticketApprovals);
            }
        }

        // BR-02 / BR-01：InProgress 必须有负责人；Closed 必须有 ClosedAt 与 Closed 历史。
        Assert.All(tickets.Where(t => t.Status == TicketStatus.InProgress), t => Assert.NotNull(t.AssigneeId));
        Assert.All(tickets.Where(t => t.Status == TicketStatus.Closed), t => Assert.NotNull(t.ClosedAt));
        var closedIds = tickets.Where(t => t.Status == TicketStatus.Closed).Select(t => t.Id).ToHashSet();
        var closedHistoryIds = test.Db.Histories.AsNoTracking()
            .Where(h => h.Action == HistoryAction.Closed)
            .Select(h => h.TicketId)
            .ToHashSet();
        Assert.All(closedIds, id => Assert.Contains(id, closedHistoryIds));

        // 丰富档幂等：重复调用不会重复写入。
        PrototypeSeeder.SeedRichDemo(test.Db);
        Assert.Equal(24, test.Db.Tickets.Count());
        Assert.Equal(11, test.Db.Approvals.Count());
    }

    [Fact]
    public async Task RichDemo_Scope_AdminSeesAll_EngineersDepartmentOpen_EmployeesOwn()
    {
        using var test = new TestDb();
        PrototypeSeeder.SeedRichDemo(test.Db);

        var expectations = new (string EmployeeNo, int[] TicketNumbers)[]
        {
            ("admin", Enumerable.Range(1, 24).ToArray()),
            ("admin2", Enumerable.Range(1, 24).ToArray()),
            ("engineer", [2, 6, 9, 10, 11]),
            ("engineer2", [1, 5, 7, 14, 15, 16, 17]),
            ("engineer3", [20, 21, 22, 24]),
            ("employee", [1, 3, 5, 7, 14, 15, 16, 17, 18, 19]),
            ("employee2", [20, 21, 22, 23, 24]),
            ("employee3", [9, 10, 11, 12, 13])
        };

        foreach (var (employeeNo, expected) in expectations)
        {
            var user = test.User(employeeNo);
            var tickets = await test.Service.GetTicketsAsync(user.Id);
            Assert.Equal(expected, tickets.Select(t => t.TicketNumber).ToArray());
        }

        var productionEngineer = test.User("engineer2");
        var productionUsers = await test.Service.GetUsersAsync(productionEngineer.Id);
        Assert.Equal(["admin2", "employee", "engineer2"], productionUsers.Select(u => u.EmployeeNo).ToArray());
        Assert.All(productionUsers, u => Assert.Equal("Production", u.Department));

        var logisticsEngineer = test.User("engineer3");
        var logisticsUsers = await test.Service.GetUsersAsync(logisticsEngineer.Id);
        Assert.Equal(["employee2", "engineer3"], logisticsUsers.Select(u => u.EmployeeNo).ToArray());
        Assert.All(logisticsUsers, u => Assert.Equal("Logistics", u.Department));
    }

    [Fact]
    public async Task RichDemo_Api_SeedDemoProfileRich_ExposesMultiRoleDataset()
    {
        using var factory = new PrototypeApiFactory(
            "Production",
            new Dictionary<string, string?>
            {
                ["Seed:DemoUsers"] = "true",
                ["Seed:DemoProfile"] = "rich"
            });

        using var admin2 = await TestAuth.CreateAuthenticatedClientAsync(factory, "admin2");
        var allTickets = await admin2.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions);
        Assert.Equal(24, allTickets!.Count);
        Assert.Equal(Enumerable.Range(1, 24), allTickets.Select(t => t.TicketNumber));

        // #10 InProgress High 已有 Approved 审批；#20 Open High 最新审批为 Rejected（可重新发起）。
        var ticket10 = allTickets.Single(t => t.TicketNumber == 10);
        var ticket10Approvals = await admin2.GetFromJsonAsync<List<ApprovalDto>>(
            $"/api/tickets/{ticket10.Id}/approvals", TestAuth.JsonOptions);
        Assert.Equal(ApprovalDecision.Approved, Assert.Single(ticket10Approvals!).Decision);

        var ticket20 = allTickets.Single(t => t.TicketNumber == 20);
        var ticket20Approvals = await admin2.GetFromJsonAsync<List<ApprovalDto>>(
            $"/api/tickets/{ticket20.Id}/approvals", TestAuth.JsonOptions);
        Assert.Equal(ApprovalDecision.Rejected, Assert.Single(ticket20Approvals!).Decision);

        using var engineer3 = await TestAuth.CreateAuthenticatedClientAsync(factory, "engineer3");
        var logisticsTickets = await engineer3.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions);
        Assert.Equal([20, 21, 22, 24], logisticsTickets!.Select(t => t.TicketNumber).ToArray());

        using var employee2 = await TestAuth.CreateAuthenticatedClientAsync(factory, "employee2");
        var ownTickets = await employee2.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions);
        Assert.Equal([20, 21, 22, 23, 24], ownTickets!.Select(t => t.TicketNumber).ToArray());
    }
}
