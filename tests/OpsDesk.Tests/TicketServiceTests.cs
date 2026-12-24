using OpsDesk.Api.Contracts;
using OpsDesk.Api.Data;
using OpsDesk.Api.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace OpsDesk.Tests;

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
        var engineer = test.User("engineer");
        var created = await test.Service.CreateAsync(
            engineer.Id, new CreateTicketRequest("照明闪烁", "LT-09", TicketPriority.Low));
        Assert.False(created.Ticket.ApprovalRequired);

        var updated = await test.Service.UpdateAsync(engineer.Id, created.Ticket.Id, new UpdateTicketRequest(Priority: TicketPriority.High));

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
        // v2.1：Engineer 只能操作本部门工单；先由 engineer 创建一张 Facility 的 Open 工单。
        var created = await test.Service.CreateAsync(
            engineer.Id, new CreateTicketRequest("传送带异响", "EQ-101", TicketPriority.Medium));

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(engineer.Id, created.Ticket.Id, new ChangeStatusRequest(TicketStatus.InProgress)));

        Assert.Equal(TicketRuleError.Validation, ex.Kind);
        Assert.Contains("BR-02", ex.Message);
        Assert.Equal(TicketStatus.Open, test.Ticket(created.Ticket.TicketNumber).Status);
    }

    [Fact]
    public async Task ChangeStatus_ToInProgress_WithAssignee_SucceedsAndWritesHistory()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var created = await test.Service.CreateAsync(
            engineer.Id, new CreateTicketRequest("传送带打滑", "EQ-102", TicketPriority.Medium));
        var ticketId = created.Ticket.Id;

        var assigned = await test.Service.AssignAsync(engineer.Id, ticketId, new AssignTicketRequest(engineer.Id));
        Assert.Equal(engineer.Id, assigned.Ticket.Assignee?.Id);

        var result = await test.Service.ChangeStatusAsync(engineer.Id, ticketId, new ChangeStatusRequest(TicketStatus.InProgress));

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
        var created = await test.Service.CreateAsync(
            engineer.Id, new CreateTicketRequest("冷却水异响", "EQ-103", TicketPriority.Medium));

        var result = await test.Service.AssignAsync(engineer.Id, created.Ticket.Id, new AssignTicketRequest(engineer.Id));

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
    public async Task GetTickets_Engineer_SeesOnlyOwnDepartmentOpenAndInProgress()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");

        var tickets = await test.Service.GetTicketsAsync(engineer.Id);

        // 种子：employee 属于 Production（#1/#3/#5/#7），engineer/admin 属于 Facility；
        // Engineer 只看本部门（Facility）未闭环：#2、#6（#4/#8 为 Closed 不在范围）。
        Assert.Equal(2, tickets.Count);
        Assert.Equal([2, 6], tickets.Select(t => t.TicketNumber).ToArray());
        Assert.All(tickets, t =>
        {
            Assert.NotEqual(TicketStatus.Closed, t.Status);
            Assert.Equal("Facility", t.Requester.Department);
        });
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

    // ---------- v2.1：部门 / BU 记录范围一致 ----------

    [Fact]
    public async Task Engineer_CannotViewOtherDepartmentTicket_DetailHistoryApprovals()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var ticket1 = test.Ticket(1); // Production、Open

        var detail = await Assert.ThrowsAsync<TicketRuleException>(() => test.Service.GetTicketAsync(engineer.Id, ticket1.Id));
        Assert.Equal(TicketRuleError.Forbidden, detail.Kind);

        var history = await Assert.ThrowsAsync<TicketRuleException>(() => test.Service.GetHistoryAsync(engineer.Id, ticket1.Id));
        Assert.Equal(TicketRuleError.Forbidden, history.Kind);

        var approvals = await Assert.ThrowsAsync<TicketRuleException>(() => test.Service.GetApprovalsAsync(engineer.Id, ticket1.Id));
        Assert.Equal(TicketRuleError.Forbidden, approvals.Kind);
    }

    [Fact]
    public async Task EngineerScope_UsesTicketDepartment_NotMutableRequesterDepartment()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var employee = test.User("employee");

        // 报修人部门改到 Facility，但已创建工单 #1 的工单部门仍为 Production，范围不应漂移。
        var trackedEmployee = await test.Db.Users.SingleAsync(u => u.Id == employee.Id);
        trackedEmployee.Department = engineer.Department;
        await test.Db.SaveChangesAsync();

        var tickets = await test.Service.GetTicketsAsync(engineer.Id);
        Assert.Equal([2, 6], tickets.Select(t => t.TicketNumber).ToArray());
        Assert.Equal("Production", test.Ticket(1).Department);

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.GetTicketAsync(engineer.Id, test.Ticket(1).Id));
        Assert.Equal(TicketRuleError.Forbidden, ex.Kind);
    }

    [Fact]
    public async Task Engineer_CannotViewOrOperateOwnDepartmentClosedTicket()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var ticket4 = test.Ticket(4); // Facility、Closed

        var detail = await Assert.ThrowsAsync<TicketRuleException>(() => test.Service.GetTicketAsync(engineer.Id, ticket4.Id));
        Assert.Equal(TicketRuleError.Forbidden, detail.Kind);

        var update = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.UpdateAsync(engineer.Id, ticket4.Id, new UpdateTicketRequest(Title: "x")));
        Assert.Equal(TicketRuleError.Forbidden, update.Kind);
    }

    [Fact]
    public async Task Engineer_CannotWriteOtherDepartmentTicket()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var ticket1 = test.Ticket(1); // Production、Open

        var assign = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.AssignAsync(engineer.Id, ticket1.Id, new AssignTicketRequest(engineer.Id)));
        Assert.Equal(TicketRuleError.Forbidden, assign.Kind);

        var update = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.UpdateAsync(engineer.Id, ticket1.Id, new UpdateTicketRequest(Title: "x")));
        Assert.Equal(TicketRuleError.Forbidden, update.Kind);

        var status = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(engineer.Id, ticket1.Id, new ChangeStatusRequest(TicketStatus.InProgress)));
        Assert.Equal(TicketRuleError.Forbidden, status.Kind);

        Assert.Equal(TicketStatus.Open, test.Ticket(1).Status);
        Assert.Null(test.Ticket(1).AssigneeId);
        Assert.Equal("空压机异响", test.Ticket(1).Title);
    }

    [Fact]
    public async Task Employee_CannotViewOtherHistoryOrApprovals_AndCannotCreateForOthers()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var engineer = test.User("engineer");
        var ticket2 = test.Ticket(2); // engineer 报修

        var history = await Assert.ThrowsAsync<TicketRuleException>(() => test.Service.GetHistoryAsync(employee.Id, ticket2.Id));
        Assert.Equal(TicketRuleError.Forbidden, history.Kind);

        var approvals = await Assert.ThrowsAsync<TicketRuleException>(() => test.Service.GetApprovalsAsync(employee.Id, ticket2.Id));
        Assert.Equal(TicketRuleError.Forbidden, approvals.Kind);

        var create = await Assert.ThrowsAsync<TicketRuleException>(() => test.Service.CreateAsync(
            employee.Id, new CreateTicketRequest("代建", "EQ-500", TicketPriority.Low, RequesterId: engineer.Id)));
        Assert.Equal(TicketRuleError.Forbidden, create.Kind);
    }

    // ---------- v2.1：字段级权限 ----------

    [Fact]
    public async Task Employee_UpdateOwnOpenTitleAndDevice_Succeeds()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var ticket1 = test.Ticket(1);

        var result = await test.Service.UpdateAsync(
            employee.Id, ticket1.Id, new UpdateTicketRequest(Title: "空压机异响（复核）", Device: "EQ-001A"));

        Assert.Equal("空压机异响（复核）", result.Ticket.Title);
        Assert.Equal("EQ-001A", result.Ticket.Device);
        Assert.Contains(result.History, h => h.Action == HistoryAction.Commented && h.Note.Contains("更新工单"));
    }

    [Fact]
    public async Task Employee_UpdatePriority_IsForbidden()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var ticket1 = test.Ticket(1); // High、Open、employee 自己的

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.UpdateAsync(employee.Id, ticket1.Id, new UpdateTicketRequest(Priority: TicketPriority.Medium)));

        Assert.Equal(TicketRuleError.Forbidden, ex.Kind);
        Assert.Equal(TicketPriority.High, test.Ticket(1).Priority);
        Assert.True(test.Ticket(1).ApprovalRequired);
    }

    [Fact]
    public async Task Employee_UpdateClosedOwnTicketTitle_IsRejectedByBr01()
    {
        using var test = new TestDb();
        var employee = test.User("employee");
        var ticket3 = test.Ticket(3); // employee 自己的 Closed 工单

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.UpdateAsync(employee.Id, ticket3.Id, new UpdateTicketRequest(Title: "篡改")));

        Assert.Equal(TicketRuleError.Conflict, ex.Kind);
        Assert.Contains("BR-01", ex.Message);
        Assert.Equal("叉车电池告警", test.Ticket(3).Title);
    }

    // ---------- v2.1：审批↔关闭联动 ----------

    [Fact]
    public async Task Close_HighTicket_WithPendingApproval_IsRejected()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket1 = test.Ticket(1); // High + Open + Pending

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, ticket1.Id, new ChangeStatusRequest(TicketStatus.Closed)));

        Assert.Equal(TicketRuleError.Conflict, ex.Kind);
        Assert.Equal(TicketStatus.Open, test.Ticket(1).Status);
        Assert.Null(test.Ticket(1).ClosedAt);
    }

    [Fact]
    public async Task Close_HighTicket_AfterRejection_IsRejected()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket5 = test.Ticket(5); // High + Open + Pending

        await test.Service.DecideApprovalAsync(
            admin.Id, ticket5.Id, new DecideApprovalRequest(ApprovalDecision.Rejected, Comment: "暂不批准"));

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, ticket5.Id, new ChangeStatusRequest(TicketStatus.Closed)));

        Assert.Equal(TicketRuleError.Conflict, ex.Kind);
        Assert.Equal(TicketStatus.Open, test.Ticket(5).Status);
    }

    [Fact]
    public async Task Close_HighTicket_AfterApproval_Succeeds()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket7 = test.Ticket(7);

        await test.Service.DecideApprovalAsync(admin.Id, ticket7.Id, new DecideApprovalRequest(ApprovalDecision.Approved));

        var closed = await test.Service.ChangeStatusAsync(admin.Id, ticket7.Id, new ChangeStatusRequest(TicketStatus.Closed));

        Assert.Equal(TicketStatus.Closed, closed.Ticket.Status);
        Assert.NotNull(closed.Ticket.ClosedAt);
    }

    [Fact]
    public async Task ResubmitApproval_AfterRejection_CreatesNewPending_AndOnlyAdminCanResubmit()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var engineer = test.User("engineer");
        var ticket1 = test.Ticket(1);

        await test.Service.DecideApprovalAsync(
            admin.Id, ticket1.Id, new DecideApprovalRequest(ApprovalDecision.Rejected, Comment: "资料不全"));

        var forbidden = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ResubmitApprovalAsync(engineer.Id, ticket1.Id));
        Assert.Equal(TicketRuleError.Forbidden, forbidden.Kind);

        var resubmitted = await test.Service.ResubmitApprovalAsync(admin.Id, ticket1.Id);

        Assert.Equal(2, resubmitted.Approvals.Count);
        Assert.Single(resubmitted.Approvals, a => a.Decision == ApprovalDecision.Rejected);
        Assert.Single(resubmitted.Approvals, a => a.Decision == ApprovalDecision.Pending);
        Assert.Contains(resubmitted.History, h => h.Note.Contains("重新发起审批"));

        // 重新发起后最新审批为 Pending，仍不能关闭。
        var closeBlocked = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ChangeStatusAsync(admin.Id, ticket1.Id, new ChangeStatusRequest(TicketStatus.Closed)));
        Assert.Equal(TicketRuleError.Conflict, closeBlocked.Kind);

        // 审批通过后才能关闭。
        await test.Service.DecideApprovalAsync(admin.Id, ticket1.Id, new DecideApprovalRequest(ApprovalDecision.Approved));
        var closed = await test.Service.ChangeStatusAsync(admin.Id, ticket1.Id, new ChangeStatusRequest(TicketStatus.Closed));
        Assert.Equal(TicketStatus.Closed, closed.Ticket.Status);
    }

    [Fact]
    public async Task ResubmitApproval_WhenPendingOrNotRequired_IsConflict()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket1 = test.Ticket(1); // Pending
        var ticket2 = test.Ticket(2); // Medium、无需审批

        var pendingConflict = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ResubmitApprovalAsync(admin.Id, ticket1.Id));
        Assert.Equal(TicketRuleError.Conflict, pendingConflict.Kind);

        var notRequiredConflict = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.ResubmitApprovalAsync(admin.Id, ticket2.Id));
        Assert.Equal(TicketRuleError.Conflict, notRequiredConflict.Kind);
    }

    // ---------- v2.1：High 降级取消审批 ----------

    [Fact]
    public async Task DowngradeHighToMedium_CancelsApproval_AndAllowsNormalClose()
    {
        using var test = new TestDb();
        var admin = test.User("admin");
        var ticket1 = test.Ticket(1); // High + Open + Pending

        var downgraded = await test.Service.UpdateAsync(
            admin.Id, ticket1.Id, new UpdateTicketRequest(Priority: TicketPriority.Medium));

        Assert.Equal(TicketPriority.Medium, downgraded.Ticket.Priority);
        Assert.False(downgraded.Ticket.ApprovalRequired);
        var approval = Assert.Single(downgraded.Approvals);
        Assert.Equal(ApprovalDecision.Cancelled, approval.Decision);
        Assert.NotNull(approval.DecidedAt);
        Assert.Contains(downgraded.History, h => h.Note.Contains("取消审批"));
        Assert.Contains(downgraded.History, h => h.Note.Contains("High 降级"));

        // 降级后按普通工单关闭，不再需要审批。
        var closed = await test.Service.ChangeStatusAsync(admin.Id, ticket1.Id, new ChangeStatusRequest(TicketStatus.Closed));
        Assert.Equal(TicketStatus.Closed, closed.Ticket.Status);
        Assert.NotNull(closed.Ticket.ClosedAt);
    }

    [Fact]
    public async Task DowngradeHighToLow_ByEngineer_IsForbidden()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer");
        var created = await test.Service.CreateAsync(
            engineer.Id, new CreateTicketRequest("高优需审批", "EQ-401", TicketPriority.High));
        Assert.True(created.Ticket.ApprovalRequired);

        var ex = await Assert.ThrowsAsync<TicketRuleException>(() =>
            test.Service.UpdateAsync(engineer.Id, created.Ticket.Id, new UpdateTicketRequest(Priority: TicketPriority.Low)));

        Assert.Equal(TicketRuleError.Forbidden, ex.Kind);
        var stored = test.Ticket(created.Ticket.TicketNumber);
        Assert.Equal(TicketPriority.High, stored.Priority);
        Assert.True(stored.ApprovalRequired);
    }

    // ---------- Week17 P1：/api/users 范围收窄 ----------

    [Fact]
    public async Task GetUsers_Employee_ReturnsOnlySelf()
    {
        using var test = new TestDb();
        var employee = test.User("employee");

        var users = await test.Service.GetUsersAsync(employee.Id);

        var only = Assert.Single(users);
        Assert.Equal("employee", only.EmployeeNo);
    }

    [Fact]
    public async Task GetUsers_Engineer_ReturnsOwnDepartmentUsers()
    {
        using var test = new TestDb();
        var engineer = test.User("engineer"); // Facility

        var users = await test.Service.GetUsersAsync(engineer.Id);

        Assert.Equal(["admin", "employee3", "engineer"], users.Select(u => u.EmployeeNo).ToArray());
        Assert.All(users, u => Assert.Equal("Facility", u.Department));
    }

    [Fact]
    public async Task GetUsers_Admin_ReturnsAllUsers()
    {
        using var test = new TestDb();
        var admin = test.User("admin");

        var users = await test.Service.GetUsersAsync(admin.Id);

        Assert.Equal(
            ["admin", "admin2", "employee", "employee2", "employee3", "engineer", "engineer2", "engineer3"],
            users.Select(u => u.EmployeeNo).ToArray());
    }
}
