using DataversePrototype.Contracts;
using DataversePrototype.Data;
using DataversePrototype.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DataversePrototype.Tests;

public sealed class TicketServiceTests
{
    // ---------- BR-03：High + Open 触发审批 ----------

    [Fact]
    public async Task Create_HighOpen_SetsApprovalRequiredAndCreatesPendingApproval()
    {
        using var test = new TestDb();
        var employee = test.User("employee");

        var result = await test.Service.CreateAsync(employee.Id, new CreateTicketRequest("空压机过热", "EQ-100", TicketPriority.High));

        Assert.Equal(9, result.Ticket.TicketNumber);
        Assert.Equal(TicketStatus.Open, result.Ticket.Status);
        Assert.True(result.Ticket.ApprovalRequired);
        var approval = Assert.Single(result.Approvals);
        Assert.Equal(ApprovalDecision.Pending, approval.Decision);
        Assert.Equal("admin", approval.Approver.EmployeeNo);
        Assert.Contains(result.History, h => h.Action == HistoryAction.Created);
        Assert.Contains(result.History, h => h.Note.Contains("BR-03"));
    }

    [Fact]
    public async Task Create_MediumOpen_DoesNotTriggerApproval()
    {
        using var test = new TestDb();
        var employee = test.User("employee");

        var result = await test.Service.CreateAsync(employee.Id, new CreateTicketRequest("门禁读卡器失灵", "AC-01", TicketPriority.Medium));

        Assert.False(result.Ticket.ApprovalRequired);
        Assert.Empty(result.Approvals);
        Assert.Single(result.History, h => h.Action == HistoryAction.Created);
    }

    [Fact]
    public async Task Create_EmptyTitle_ThrowsValidation()
    {
        using var test = new TestDb();
        var employee = test.User("employee");

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.CreateAsync(employee.Id, new CreateTicketRequest("   ", "EQ-100", TicketPriority.Low)));

        Assert.Equal(TicketRuleError.Validation, ex.Kind);
    }

    [Fact]
    public async Task Update_PriorityToHigh_OnOpenTicket_TriggersApproval()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var created = await test.Service.CreateAsync(employee.Id, new CreateTicketRequest("照明闪烁", "LT-09", TicketPriority.Low));
        Assert.False(created.Ticket.ApprovalRequired);

        var updated = await test.Service.UpdateAsync(employee.Id, created.Ticket.Id, new UpdateTicketRequest(Priority: TicketPriority.High));

        Assert.True(updated.Ticket.ApprovalRequired);
        var approval = Assert.Single(updated.Approvals);
        Assert.Equal(ApprovalDecision.Pending, approval.Decision);
        Assert.Contains(updated.History, h => h.Action == HistoryAction.Commented && h.Note.Contains("优先级"));
    }

    // ---------- BR-02：InProgress 必须有 Assignee ----------

    [Fact]
    public async Task ChangeStatus_ToInProgress_WithoutAssignee_IsRejected()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var ticket1 = test.Ticket(1); // Open、无负责人

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(engineer.Id, ticket1.Id, new ChangeStatusRequest(TicketStatus.InProgress)));

        Assert.Equal(TicketRuleError.Validation, ex.Kind);
        Assert.Contains("BR-02", ex.Message);
        Assert.Equal(TicketStatus.Open, test.Ticket(1).Status);
    }

    [Fact]
    public async Task ChangeStatus_ToInProgress_WithAssignee_SucceedsAndWritesHistory()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var ticket1 = test.Ticket(1);

        var assigned = await test.Service.AssignAsync(engineer.Id, ticket1.Id, new AssignTicketRequest(engineer.Id));
        Assert.Equal(engineer.Id, assigned.Ticket.Assignee?.Id);

        var result = await test.Service.ChangeStatusAsync(engineer.Id, ticket1.Id, new ChangeStatusRequest(TicketStatus.InProgress));

        Assert.Equal(TicketStatus.InProgress, result.Ticket.Status);
        Assert.Contains(result.History, h => h.Action == HistoryAction.Assigned);
        var last = result.History.Last();
        Assert.Equal(HistoryAction.StatusChanged, last.Action);
        Assert.Contains("Open → InProgress", last.Note);
    }

    // ---------- 分配与权限 ----------

    [Fact]
    public async Task Assign_ByEngineer_UpdatesAssigneeAndWritesHistory()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var ticket5 = test.Ticket(5); // Open、无负责人

        var result = await test.Service.AssignAsync(engineer.Id, ticket5.Id, new AssignTicketRequest(engineer.Id));

        Assert.Equal(engineer.Id, result.Ticket.Assignee?.Id);
        Assert.Equal("engineer", result.Ticket.Assignee?.EmployeeNo);
        Assert.Contains(result.History, h => h.Action == HistoryAction.Assigned && h.Note.Contains("李强"));
    }

    [Fact]
    public async Task Assign_ByEmployee_IsForbidden()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var engineer = test.User("engineer");
        var ticket1 = test.Ticket(1);

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.AssignAsync(employee.Id, ticket1.Id, new AssignTicketRequest(engineer.Id)));

        Assert.Equal(TicketRuleError.Forbidden, ex.Kind);
        Assert.Null(test.Ticket(1).AssigneeId);
    }

    // ---------- BR-01：Closed 必填 ClosedAt 且不可改关键字段 ----------

    [Fact]
    public async Task Close_WithoutClosedAt_AutoFillsClosedAt()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket2 = test.Ticket(2); // InProgress、有负责人

        var result = await test.Service.ChangeStatusAsync(admin.Id, ticket2.Id, new ChangeStatusRequest(TicketStatus.Closed));

        Assert.Equal(TicketStatus.Closed, result.Ticket.Status);
        Assert.NotNull(result.Ticket.ClosedAt);
        Assert.Equal(HistoryAction.Closed, result.History.Last().Action);
    }

    [Fact]
    public async Task Close_WithProvidedClosedAt_UsesProvidedValue()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket2 = test.Ticket(2);
        var closedAt = new DateTime(2026, 12, 16, 9, 30, 0, DateTimeKind.Utc);

        var result = await test.Service.ChangeStatusAsync(
            admin.Id, ticket2.Id, new ChangeStatusRequest(TicketStatus.Closed, closedAt));

        Assert.Equal(closedAt, result.Ticket.ClosedAt);
    }

    [Fact]
    public async Task Close_ByEngineer_IsForbidden()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var ticket2 = test.Ticket(2);

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(engineer.Id, ticket2.Id, new ChangeStatusRequest(TicketStatus.Closed)));

        Assert.Equal(TicketRuleError.Forbidden, ex.Kind);
        Assert.Equal(TicketStatus.InProgress, test.Ticket(2).Status);
    }

    [Fact]
    public async Task ClosedTicket_UpdateKeyFields_IsRejectedByBr01()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket3 = test.Ticket(3); // Closed High

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.UpdateAsync(admin.Id, ticket3.Id, new UpdateTicketRequest(Title: "被篡改的标题")));

        Assert.Equal(TicketRuleError.Conflict, ex.Kind);
        Assert.Contains("BR-01", ex.Message);
        Assert.Equal("叉车电池告警", test.Ticket(3).Title);
        Assert.Equal(TicketPriority.High, test.Ticket(3).Priority);
    }

    [Fact]
    public async Task ClosedTicket_Assign_IsRejectedByBr01()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket3 = test.Ticket(3);

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.AssignAsync(admin.Id, ticket3.Id, new AssignTicketRequest(admin.Id)));

        Assert.Equal(TicketRuleError.Conflict, ex.Kind);
        Assert.Equal(test.User("engineer").Id, test.Ticket(3).AssigneeId);
    }

    [Fact]
    public async Task Update_ByEmployee_OnOthersTicket_IsForbidden()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var ticket2 = test.Ticket(2); // 报修人是 engineer

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.UpdateAsync(employee.Id, ticket2.Id, new UpdateTicketRequest(Title: "代改")));

        Assert.Equal(TicketRuleError.Forbidden, ex.Kind);
    }

    // ---------- 审批 ----------

    [Fact]
    public async Task Approve_SetsDecisionDecidedAtAndWritesHistory()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket1 = test.Ticket(1); // High + Open，带 1 条 Pending 审批

        var result = await test.Service.DecideApprovalAsync(
            admin.Id, ticket1.Id, new DecideApprovalRequest(ApprovalDecision.Approved, Comment: "同意更换备件"));

        var approval = Assert.Single(result.Approvals);
        Assert.Equal(ApprovalDecision.Approved, approval.Decision);
        Assert.NotNull(approval.DecidedAt);
        Assert.Equal("同意更换备件", approval.Comment);
        Assert.Equal(ticket1.Id, approval.TicketId);
        Assert.Contains(result.History, h => h.Action == HistoryAction.Commented && h.Note.Contains("审批通过"));

        var stored = await test.Db.Approvals.AsNoTracking().SingleAsync(a => a.TicketId == ticket1.Id);
        Assert.Equal(ApprovalDecision.Approved, stored.Decision);
        Assert.NotNull(stored.DecidedAt);
    }

    [Fact]
    public async Task Reject_RecordsDecisionCommentAndHistory()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket5 = test.Ticket(5);

        var result = await test.Service.DecideApprovalAsync(
            admin.Id, ticket5.Id, new DecideApprovalRequest(ApprovalDecision.Rejected, Comment: "预算不足"));

        var approval = Assert.Single(result.Approvals);
        Assert.Equal(ApprovalDecision.Rejected, approval.Decision);
        Assert.Equal("预算不足", approval.Comment);
        Assert.NotNull(approval.DecidedAt);
        Assert.Contains(result.History, h => h.Note.Contains("审批驳回") && h.Note.Contains("预算不足"));
    }

    [Fact]
    public async Task Approval_Twice_AndByNonAdmin_AreRejected()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var engineer = test.User("engineer");
        var ticket7 = test.Ticket(7);

        var forbidden = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.DecideApprovalAsync(engineer.Id, ticket7.Id, new DecideApprovalRequest(ApprovalDecision.Approved)));
        Assert.Equal(TicketRuleError.Forbidden, forbidden.Kind);

        var pendingDecision = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.DecideApprovalAsync(admin.Id, ticket7.Id, new DecideApprovalRequest(ApprovalDecision.Pending)));
        Assert.Equal(TicketRuleError.Validation, pendingDecision.Kind);

        var first = await test.Service.DecideApprovalAsync(admin.Id, ticket7.Id, new DecideApprovalRequest(ApprovalDecision.Approved));
        var approvalId = first.Approvals.Single().Id;

        var conflict = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.DecideApprovalAsync(admin.Id, ticket7.Id, new DecideApprovalRequest(ApprovalDecision.Rejected, approvalId)));
        Assert.Equal(TicketRuleError.Conflict, conflict.Kind);
    }

    // ---------- BR-04（简化）：Admin 重开 ----------

    [Fact]
    public async Task Reopen_ByAdmin_ClearsClosedAt_AndEngineerIsForbidden()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var engineer = test.User("engineer");
        var ticket4 = test.Ticket(4); // Closed

        var forbidden = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(engineer.Id, ticket4.Id, new ChangeStatusRequest(TicketStatus.Open)));
        Assert.Equal(TicketRuleError.Forbidden, forbidden.Kind);

        var reopened = await test.Service.ChangeStatusAsync(admin.Id, ticket4.Id, new ChangeStatusRequest(TicketStatus.Open));

        Assert.Equal(TicketStatus.Open, reopened.Ticket.Status);
        Assert.Null(reopened.Ticket.ClosedAt);
        Assert.Contains(reopened.History, h => h.Action == HistoryAction.StatusChanged);
    }

    // ---------- 查询与角色范围 ----------

    [Fact]
    public async Task GetTickets_Employee_SeesOnlyOwnTickets()
    {
        using var test = new TestDb();
        var employee = test.User("employee");

        var tickets = await test.Service.GetTicketsAsync(employee.Id);

        Assert.Equal(4, tickets.Count);
        Assert.Equal([1, 3, 5, 7], tickets.Select(t => t.TicketNumber).ToArray());
        Assert.All(tickets, t => Assert.Equal("employee", t.Requester.EmployeeNo));
    }

    [Fact]
    public async Task GetTickets_Engineer_SeesOpenAndInProgressOnly()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");

        var tickets = await test.Service.GetTicketsAsync(engineer.Id);

        Assert.Equal(5, tickets.Count);
        Assert.Equal([1, 2, 5, 6, 7], tickets.Select(t => t.TicketNumber).ToArray());
        Assert.All(tickets, t => Assert.NotEqual(TicketStatus.Closed, t.Status));
    }

    [Fact]
    public async Task GetTickets_Admin_SeesAllAndSupportsFilters()
    {
        using var test = new TestDb();
        var admin = test.User("admin");

        var all = await test.Service.GetTicketsAsync(admin.Id);
        Assert.Equal(8, all.Count);

        var closed = await test.Service.GetTicketsAsync(admin.Id, status: TicketStatus.Closed);
        Assert.Equal(3, closed.Count);
        Assert.All(closed, t => Assert.Equal(TicketStatus.Closed, t.Status));

        var high = await test.Service.GetTicketsAsync(admin.Id, priority: TicketPriority.High);
        Assert.Equal(4, high.Count);

        var closedHigh = await test.Service.GetTicketsAsync(admin.Id, TicketStatus.Closed, TicketPriority.High);
        Assert.Single(closedHigh);
        Assert.Equal(3, closedHigh[0].TicketNumber);
    }

    [Fact]
    public async Task GetTicket_OutOfScope_EmployeeIsForbidden()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var ticket2 = test.Ticket(2); // 报修人 engineer

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.GetTicketAsync(employee.Id, ticket2.Id));

        Assert.Equal(TicketRuleError.Forbidden, ex.Kind);
    }

    [Fact]
    public async Task GetHistory_AndApprovals_ReturnSeedRecords()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket3 = test.Ticket(3); // Closed
        var ticket1 = test.Ticket(1);  // High + Open

        var history = await test.Service.GetHistoryAsync(admin.Id, ticket3.Id);
        Assert.Contains(history, h => h.Action == HistoryAction.Created);
        Assert.Contains(history, h => h.Action == HistoryAction.Closed);

        var approvals = await test.Service.GetApprovalsAsync(admin.Id, ticket1.Id);
        Assert.Single(approvals);
        Assert.Equal(ApprovalDecision.Pending, approvals[0].Decision);
    }
}
