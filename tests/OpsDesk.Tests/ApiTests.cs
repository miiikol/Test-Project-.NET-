using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpsDesk.Api.Contracts;
using OpsDesk.Api.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpsDesk.Tests;

public sealed class ApiTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static Task<HttpClient> LoginAsync(PrototypeApiFactory factory, string username) =>
        TestAuth.CreateAuthenticatedClientAsync(factory, username);

    [Fact]
    public async Task Health_ReturnsOkWithoutAuthentication()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Tickets_WithoutBearerToken_Returns401Problem()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var missing = await client.GetAsync("/api/tickets");

        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Contains("application/problem+json", missing.Content.Headers.ContentType?.ToString());
        Assert.Contains("Bearer", missing.Headers.WwwAuthenticate.ToString());
        Assert.Contains("unauthorized", await missing.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetTickets_AuthenticatedScopes_ReturnExpectedCounts()
    {
        using var factory = new PrototypeApiFactory();

        using var admin = await LoginAsync(factory, "admin");
        var adminTickets = await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions);
        Assert.Equal(8, adminTickets!.Count);

        using var employee = await LoginAsync(factory, "employee");
        var employeeTickets = await employee.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions);
        Assert.Equal(4, employeeTickets!.Count);
        Assert.All(employeeTickets, t => Assert.Equal("employee", t.Requester.EmployeeNo));

        using var engineer = await LoginAsync(factory, "engineer");
        var engineerTickets = await engineer.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions);
        Assert.Equal(2, engineerTickets!.Count);
        Assert.Equal([2, 6], engineerTickets.Select(t => t.TicketNumber).ToArray());
        Assert.All(engineerTickets, t =>
        {
            Assert.NotEqual(TicketStatus.Closed, t.Status);
            Assert.Equal("Facility", t.Requester.Department);
        });
    }

    [Fact]
    public async Task Approvals_CreateHighOpenThenAdminApproves_UpdatesApprovalAndHistory()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await LoginAsync(factory, "employee");
        using var admin = await LoginAsync(factory, "admin");

        var createResponse = await employee.PostAsJsonAsync(
            "/api/tickets",
            new CreateTicketRequest("冷却泵异响", "EQ-200", TicketPriority.High),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.True(created!.Ticket.ApprovalRequired);
        Assert.Equal(ApprovalDecision.Pending, Assert.Single(created.Approvals).Decision);

        var approveResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{created.Ticket.Id}/approvals",
            new DecideApprovalRequest(ApprovalDecision.Approved, Comment: "同意处理"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);
        var approved = await approveResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(ApprovalDecision.Approved, Assert.Single(approved!.Approvals).Decision);
        Assert.NotNull(approved.Approvals[0].DecidedAt);
        Assert.Contains(approved.History, h => h.Note.Contains("审批通过"));
    }

    [Fact]
    public async Task FullFlow_CreateAssignInProgressClose_RecordsHistoryAndClosedAt()
    {
        using var factory = new PrototypeApiFactory();
        using var engineer = await LoginAsync(factory, "engineer");
        using var admin = await LoginAsync(factory, "admin");

        var users = await engineer.GetFromJsonAsync<List<UserDto>>("/api/users", JsonOptions);
        var engineerUser = users!.Single(u => u.EmployeeNo == "engineer");

        // v2.1：Engineer 只能操作本部门（Facility）工单，因此由 engineer 自己创建再流转。
        var createResponse = await engineer.PostAsJsonAsync(
            "/api/tickets",
            new CreateTicketRequest("传送带打滑", "EQ-300", TicketPriority.Medium),
            JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        var ticketId = created!.Ticket.Id;

        var assignResponse = await engineer.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/assign",
            new AssignTicketRequest(engineerUser.Id),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, assignResponse.StatusCode);

        var progressResponse = await engineer.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status",
            new ChangeStatusRequest(TicketStatus.InProgress),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, progressResponse.StatusCode);
        var inProgress = await progressResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.InProgress, inProgress!.Ticket.Status);

        var closeResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status",
            new ChangeStatusRequest(TicketStatus.Closed),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, closeResponse.StatusCode);
        var closed = await closeResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.Closed, closed!.Ticket.Status);
        Assert.NotNull(closed.Ticket.ClosedAt);

        var history = await admin.GetFromJsonAsync<List<HistoryDto>>($"/api/tickets/{ticketId}/history", JsonOptions);
        Assert.Equal(
            [HistoryAction.Created, HistoryAction.Assigned, HistoryAction.StatusChanged, HistoryAction.Closed],
            history!.Select(h => h.Action).ToArray());
    }

    [Fact]
    public async Task RuleViolations_ReturnExpectedProblemStatusCodes()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await LoginAsync(factory, "admin");
        using var engineer = await LoginAsync(factory, "engineer");
        using var employee = await LoginAsync(factory, "employee");

        var tickets = (await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions))!;
        var ticket1 = tickets.Single(t => t.TicketNumber == 1); // Production、Open、无负责人
        var ticket2 = tickets.Single(t => t.TicketNumber == 2);  // Facility、InProgress
        var ticket3 = tickets.Single(t => t.TicketNumber == 3);  // Closed

        // BR-02：本部门无负责人不能进入 InProgress → 400。
        var createdByEngineer = await engineer.PostAsJsonAsync(
            "/api/tickets",
            new CreateTicketRequest("本部门待处理", "EQ-310", TicketPriority.Medium),
            JsonOptions);
        var facilityTicket = await createdByEngineer.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        var br02 = await engineer.PostAsJsonAsync(
            $"/api/tickets/{facilityTicket!.Ticket.Id}/status",
            new ChangeStatusRequest(TicketStatus.InProgress),
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, br02.StatusCode);
        Assert.Contains("BR-02", await br02.Content.ReadAsStringAsync());

        // Engineer 不能关闭工单 → 403。
        var forbiddenClose = await engineer.PostAsJsonAsync(
            $"/api/tickets/{ticket2.Id}/status",
            new ChangeStatusRequest(TicketStatus.Closed),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenClose.StatusCode);

        // BR-01：Closed 后修改标题 → 409。
        var br01 = await admin.PutAsJsonAsync(
            $"/api/tickets/{ticket3.Id}",
            new UpdateTicketRequest(Title: "篡改标题"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, br01.StatusCode);
        Assert.Contains("BR-01", await br01.Content.ReadAsStringAsync());

        // Employee 分配工单 → 403；Employee 查看他人工单 → 403。
        var assignForbidden = await employee.PostAsJsonAsync(
            $"/api/tickets/{ticket1.Id}/assign",
            new AssignTicketRequest(Guid.NewGuid()),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, assignForbidden.StatusCode);

        var outOfScope = await employee.GetAsync($"/api/tickets/{ticket2.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, outOfScope.StatusCode);
    }

    [Fact]
    public async Task EngineerScope_Api_ListsOnlyOwnDepartmentOpenInProgress_AndBlocksDetailAndWrites()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await LoginAsync(factory, "admin");
        using var engineer = await LoginAsync(factory, "engineer");
        using var employee = await LoginAsync(factory, "employee");

        var adminTickets = (await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions))!;
        var productionOpen = adminTickets.Single(t => t.TicketNumber == 1); // Production、Open
        var facilityClosed = adminTickets.Single(t => t.TicketNumber == 4);  // Facility、Closed

        var engineerTickets = (await engineer.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions))!;
        Assert.Equal([2, 6], engineerTickets.Select(t => t.TicketNumber).ToArray());

        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.GetAsync($"/api/tickets/{productionOpen.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.GetAsync($"/api/tickets/{productionOpen.Id}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.GetAsync($"/api/tickets/{productionOpen.Id}/approvals")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.GetAsync($"/api/tickets/{facilityClosed.Id}")).StatusCode);

        var users = (await admin.GetFromJsonAsync<List<UserDto>>("/api/users", JsonOptions))!;
        var engineerUser = users.Single(u => u.EmployeeNo == "engineer");
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.PostAsJsonAsync(
            $"/api/tickets/{productionOpen.Id}/assign", new AssignTicketRequest(engineerUser.Id), JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.PostAsJsonAsync(
            $"/api/tickets/{productionOpen.Id}/status", new ChangeStatusRequest(TicketStatus.InProgress), JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.PutAsJsonAsync(
            $"/api/tickets/{productionOpen.Id}", new UpdateTicketRequest(Title: "cross-dept"), JsonOptions)).StatusCode);

        // Employee 不能查看他人工单历史/审批。
        var other = adminTickets.Single(t => t.TicketNumber == 2);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync($"/api/tickets/{other.Id}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync($"/api/tickets/{other.Id}/approvals")).StatusCode);
    }

    [Fact]
    public async Task EmployeeFieldPermissions_Api_TitleOkPriorityForbidden_ClosedTitleConflict()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await LoginAsync(factory, "admin");
        using var employee = await LoginAsync(factory, "employee");

        var tickets = (await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions))!;
        var ownOpen = tickets.Single(t => t.TicketNumber == 1);   // employee、Open、High
        var ownClosed = tickets.Single(t => t.TicketNumber == 3); // employee、Closed

        var titleResponse = await employee.PutAsJsonAsync(
            $"/api/tickets/{ownOpen.Id}", new UpdateTicketRequest(Title: "空压机异响（复核）"), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, titleResponse.StatusCode);
        var updated = await titleResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal("空压机异响（复核）", updated!.Ticket.Title);

        var priorityResponse = await employee.PutAsJsonAsync(
            $"/api/tickets/{ownOpen.Id}", new UpdateTicketRequest(Priority: TicketPriority.Medium), JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, priorityResponse.StatusCode);

        var after = await admin.GetFromJsonAsync<TicketDetailDto>($"/api/tickets/{ownOpen.Id}", JsonOptions);
        Assert.Equal(TicketPriority.High, after!.Ticket.Priority);

        var closedResponse = await employee.PutAsJsonAsync(
            $"/api/tickets/{ownClosed.Id}", new UpdateTicketRequest(Title: "篡改"), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, closedResponse.StatusCode);
        Assert.Contains("BR-01", await closedResponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HighOpen_CloseRequiresApproval_ThenApprovedCanClose_Api()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await LoginAsync(factory, "employee");
        using var admin = await LoginAsync(factory, "admin");

        var createResponse = await employee.PostAsJsonAsync(
            "/api/tickets", new CreateTicketRequest("高压泵异常", "EQ-500", TicketPriority.High), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        var ticketId = created!.Ticket.Id;

        var blocked = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var approveResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/approvals",
            new DecideApprovalRequest(ApprovalDecision.Approved, Comment: "同意"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);

        var closeResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, closeResponse.StatusCode);
        var closed = await closeResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.Closed, closed!.Ticket.Status);
        Assert.NotNull(closed.Ticket.ClosedAt);
    }

    [Fact]
    public async Task RejectedApproval_ResubmitThenApproveAndClose_Api()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await LoginAsync(factory, "employee");
        using var engineer = await LoginAsync(factory, "engineer");
        using var admin = await LoginAsync(factory, "admin");

        var createResponse = await employee.PostAsJsonAsync(
            "/api/tickets", new CreateTicketRequest("高温报警", "EQ-501", TicketPriority.High), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        var ticketId = created!.Ticket.Id;

        var rejectResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/approvals",
            new DecideApprovalRequest(ApprovalDecision.Rejected, Comment: "信息不足"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, rejectResponse.StatusCode);

        var blocked = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var forbiddenResubmit = await engineer.PostAsync(
            $"/api/tickets/{ticketId}/approvals/resubmit", new StringContent(string.Empty));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResubmit.StatusCode);

        var resubmitResponse = await admin.PostAsync(
            $"/api/tickets/{ticketId}/approvals/resubmit", new StringContent(string.Empty));
        Assert.Equal(HttpStatusCode.OK, resubmitResponse.StatusCode);
        var resubmitted = await resubmitResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(2, resubmitted!.Approvals.Count);
        Assert.Single(resubmitted.Approvals, a => a.Decision == ApprovalDecision.Pending);

        var blockedAgain = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, blockedAgain.StatusCode);

        var approveResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/approvals", new DecideApprovalRequest(ApprovalDecision.Approved), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);

        var closeResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, closeResponse.StatusCode);
        var closed = await closeResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.Closed, closed!.Ticket.Status);
    }

    [Fact]
    public async Task DowngradeHigh_CancelsApprovalAndAllowsNormalClose_Api()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await LoginAsync(factory, "employee");
        using var admin = await LoginAsync(factory, "admin");

        var createResponse = await employee.PostAsJsonAsync(
            "/api/tickets", new CreateTicketRequest("冷却塔异常", "EQ-502", TicketPriority.High), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        var ticketId = created!.Ticket.Id;
        Assert.True(created.Ticket.ApprovalRequired);

        var downgradeResponse = await admin.PutAsJsonAsync(
            $"/api/tickets/{ticketId}", new UpdateTicketRequest(Priority: TicketPriority.Medium), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, downgradeResponse.StatusCode);
        var downgraded = await downgradeResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.False(downgraded!.Ticket.ApprovalRequired);
        Assert.Equal(ApprovalDecision.Cancelled, Assert.Single(downgraded.Approvals).Decision);
        Assert.Contains(downgraded.History, h => h.Note.Contains("取消审批"));

        var closeResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, closeResponse.StatusCode);
        var closed = await closeResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.Closed, closed!.Ticket.Status);
        Assert.NotNull(closed.Ticket.ClosedAt);
    }

    [Fact]
    public async Task ReopenHighTicket_RequiresNewApproval_E2E()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await LoginAsync(factory, "employee");
        using var admin = await LoginAsync(factory, "admin");

        var createResponse = await employee.PostAsJsonAsync(
            "/api/tickets", new CreateTicketRequest("重开重新审批", "EQ-610", TicketPriority.High), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        var ticketId = created!.Ticket.Id;

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/approvals", new DecideApprovalRequest(ApprovalDecision.Approved), JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions)).StatusCode);

        var reopenResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Open), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, reopenResponse.StatusCode);
        var reopened = await reopenResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.Open, reopened!.Ticket.Status);
        Assert.Null(reopened.Ticket.ClosedAt);
        Assert.True(reopened.Ticket.ApprovalRequired);
        Assert.Equal(2, reopened.Approvals.Count);
        Assert.Single(reopened.Approvals, a => a.Decision == ApprovalDecision.Approved);
        Assert.Single(reopened.Approvals, a => a.Decision == ApprovalDecision.Pending);

        var blocked = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("approval_pending", await blocked.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/approvals", new DecideApprovalRequest(ApprovalDecision.Approved), JsonOptions)).StatusCode);
        var closeResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, closeResponse.StatusCode);
        var closed = await closeResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.Closed, closed!.Ticket.Status);
    }

    [Fact]
    public async Task ReopenMediumTicket_ClosesDirectlyWithoutApproval_Api()
    {
        using var factory = new PrototypeApiFactory();
        using var engineer = await LoginAsync(factory, "engineer");
        using var admin = await LoginAsync(factory, "admin");

        var users = (await engineer.GetFromJsonAsync<List<UserDto>>("/api/users", JsonOptions))!;
        var engineerUser = users.Single(u => u.EmployeeNo == "engineer");

        var createResponse = await engineer.PostAsJsonAsync(
            "/api/tickets", new CreateTicketRequest("中优重开", "EQ-611", TicketPriority.Medium), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        var ticketId = created!.Ticket.Id;
        Assert.Equal(HttpStatusCode.OK, (await engineer.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/assign", new AssignTicketRequest(engineerUser.Id), JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await engineer.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.InProgress), JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions)).StatusCode);

        var reopenResponse = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Open), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, reopenResponse.StatusCode);
        var reopened = await reopenResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.Open, reopened!.Ticket.Status);
        Assert.Null(reopened.Ticket.ClosedAt);
        Assert.False(reopened.Ticket.ApprovalRequired);
        Assert.Empty(reopened.Approvals);

        var closeAgain = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, closeAgain.StatusCode);
        var closed = await closeAgain.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        Assert.Equal(TicketStatus.Closed, closed!.Ticket.Status);
    }

    [Fact]
    public async Task SameVersionUpdate_OneSuccessOneConflict_NoSilentOverwrite_Api()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await LoginAsync(factory, "admin");
        using var employee = await LoginAsync(factory, "employee");

        var tickets = (await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions))!;
        var ticket1 = tickets.Single(t => t.TicketNumber == 1);
        var version = ticket1.Version;

        var first = await employee.PutAsJsonAsync(
            $"/api/tickets/{ticket1.Id}", new UpdateTicketRequest(Title: "并发修改 A", Version: version), JsonOptions);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await employee.PutAsJsonAsync(
            $"/api/tickets/{ticket1.Id}", new UpdateTicketRequest(Title: "并发修改 B", Version: version), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("concurrency_conflict", await second.Content.ReadAsStringAsync());

        var detail = await admin.GetFromJsonAsync<TicketDetailDto>($"/api/tickets/{ticket1.Id}", JsonOptions);
        Assert.Equal("并发修改 A", detail!.Ticket.Title);
        Assert.Equal(version + 1, detail.Ticket.Version);
    }

    [Fact]
    public async Task ConcurrentCreates_ReturnDistinctTicketNumbers_Api()
    {
        using var factory = new PrototypeApiFactory();
        using var engineer = await LoginAsync(factory, "engineer");

        var tasks = Enumerable.Range(0, 4).Select(i => engineer.PostAsJsonAsync(
            "/api/tickets",
            new CreateTicketRequest($"并发创建 API {i}", $"EQ-8{i:00}", TicketPriority.Medium),
            JsonOptions)).ToArray();
        var responses = await Task.WhenAll(tasks);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var created = await Task.WhenAll(responses.Select(r => r.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions)));
        var numbers = created.Select(c => c!.Ticket.TicketNumber).OrderBy(n => n).ToArray();

        Assert.Equal([9, 10, 11, 12], numbers);
    }

    [Fact]
    public async Task CloseHigh_ReturnsSpecificApprovalErrorCodes_Api()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await LoginAsync(factory, "employee");
        using var admin = await LoginAsync(factory, "admin");

        var createResponse = await employee.PostAsJsonAsync(
            "/api/tickets", new CreateTicketRequest("错误码测试", "EQ-612", TicketPriority.High), JsonOptions);
        var created = await createResponse.Content.ReadFromJsonAsync<TicketDetailDto>(JsonOptions);
        var ticketId = created!.Ticket.Id;

        var pendingClose = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, pendingClose.StatusCode);
        Assert.Contains("approval_pending", await pendingClose.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/approvals",
            new DecideApprovalRequest(ApprovalDecision.Rejected, Comment: "驳回"),
            JsonOptions)).StatusCode);

        var rejectedClose = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/status", new ChangeStatusRequest(TicketStatus.Closed), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, rejectedClose.StatusCode);
        Assert.Contains("approval_rejected", await rejectedClose.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Users_Api_ScopeNarrowing_EmployeeSelf_EngineerDepartment_AdminAll()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await LoginAsync(factory, "employee");
        using var engineer = await LoginAsync(factory, "engineer");
        using var admin = await LoginAsync(factory, "admin");

        var employeeUsers = (await employee.GetFromJsonAsync<List<UserDto>>("/api/users", JsonOptions))!;
        Assert.Equal(["employee"], employeeUsers.Select(u => u.EmployeeNo).ToArray());

        var engineerUsers = (await engineer.GetFromJsonAsync<List<UserDto>>("/api/users", JsonOptions))!;
        Assert.Equal(["admin", "employee3", "engineer"], engineerUsers.Select(u => u.EmployeeNo).ToArray());
        Assert.All(engineerUsers, u => Assert.Equal("Facility", u.Department));

        var adminUsers = (await admin.GetFromJsonAsync<List<UserDto>>("/api/users", JsonOptions))!;
        Assert.Equal(
            ["admin", "admin2", "employee", "employee2", "employee3", "engineer", "engineer2", "engineer3"],
            adminUsers.Select(u => u.EmployeeNo).ToArray());
    }

    [Fact]
    public async Task DemoPage_IsServed_AndContainsWorkbenchAndSubErrorCodes()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/demo.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("text/html", response.Content.Headers.ContentType?.ToString());
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("OpsDesk", html);
        Assert.Contains("type=\"password\"", html);
        Assert.Contains("/api/auth/login", html);
        Assert.Contains("/api/tickets", html);
        Assert.Contains("approval_pending", html);
    }

    [Fact]
    public async Task Root_RedirectsToDemoPage()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/demo.html", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task AppRoute_RedirectsToTrailingSlashForStaticShell()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/app");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/app/", response.Headers.Location?.ToString());
    }
}
