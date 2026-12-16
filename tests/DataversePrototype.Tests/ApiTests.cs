using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DataversePrototype.Contracts;
using DataversePrototype.Data;
using Xunit;

namespace DataversePrototype.Tests;

public sealed class ApiTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static HttpClient CreateClient(PrototypeApiFactory factory, string? demoUser)
    {
        var client = factory.CreateClient();
        if (demoUser is not null)
        {
            client.DefaultRequestHeaders.Add("X-Demo-User", demoUser);
        }

        return client;
    }

    [Fact]
    public async Task Health_ReturnsOkWithoutDemoUser()
    {
        using var factory = new PrototypeApiFactory();
        using var client = CreateClient(factory, null);

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Tickets_WithoutOrUnknownDemoUser_Returns401Problem()
    {
        using var factory = new PrototypeApiFactory();

        using var noHeader = CreateClient(factory, null);
        var missing = await noHeader.GetAsync("/api/tickets");
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Contains("application/problem+json", missing.Content.Headers.ContentType?.ToString());
        Assert.Contains("demo_user_required", await missing.Content.ReadAsStringAsync());

        using var unknown = CreateClient(factory, "nobody");
        var invalid = await unknown.GetAsync("/api/tickets");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Contains("demo_user_unknown", await invalid.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetTickets_DemoUserScopes_ReturnExpectedCounts()
    {
        using var factory = new PrototypeApiFactory();

        using var admin = CreateClient(factory, "admin");
        var adminTickets = await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions);
        Assert.Equal(8, adminTickets!.Count);

        using var employee = CreateClient(factory, "employee");
        var employeeTickets = await employee.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions);
        Assert.Equal(4, employeeTickets!.Count);
        Assert.All(employeeTickets, t => Assert.Equal("employee", t.Requester.EmployeeNo));

        using var engineer = CreateClient(factory, "engineer");
        var engineerTickets = await engineer.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions);
        Assert.Equal(5, engineerTickets!.Count);
        Assert.All(engineerTickets, t => Assert.NotEqual(TicketStatus.Closed, t.Status));
    }

    [Fact]
    public async Task Approvals_CreateHighOpenThenAdminApproves_UpdatesApprovalAndHistory()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = CreateClient(factory, "employee");
        using var admin = CreateClient(factory, "admin");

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
        using var employee = CreateClient(factory, "employee");
        using var engineer = CreateClient(factory, "engineer");
        using var admin = CreateClient(factory, "admin");

        var users = await employee.GetFromJsonAsync<List<UserDto>>("/api/users", JsonOptions);
        var engineerUser = users!.Single(u => u.EmployeeNo == "engineer");

        var createResponse = await employee.PostAsJsonAsync(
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
        using var admin = CreateClient(factory, "admin");
        using var engineer = CreateClient(factory, "engineer");
        using var employee = CreateClient(factory, "employee");

        var tickets = (await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", JsonOptions))!;
        var ticket1 = tickets.Single(t => t.TicketNumber == 1); // Open、无负责人
        var ticket2 = tickets.Single(t => t.TicketNumber == 2);  // InProgress
        var ticket3 = tickets.Single(t => t.TicketNumber == 3);  // Closed

        // BR-02：无负责人不能进入 InProgress → 400。
        var br02 = await engineer.PostAsJsonAsync(
            $"/api/tickets/{ticket1.Id}/status",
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
}
