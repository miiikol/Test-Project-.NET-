using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Maintenance.Api.Models;
using Maintenance.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Maintenance.Api.Tests.IntegrationTests;

public sealed class AuthMatrixTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AuthMatrixTests(ApiFactory factory) => _factory = factory;

    private Task<HttpClient> EmployeeAsync() =>
        _factory.CreateClientAsAsync(TestAuth.EmployeeUser, TestAuth.EmployeePassword);

    private Task<HttpClient> EngineerAsync() =>
        _factory.CreateClientAsAsync(TestAuth.EngineerUser, TestAuth.EngineerPassword);

    private Task<HttpClient> AdminAsync() =>
        _factory.CreateClientAsAsync(TestAuth.AdminUser, TestAuth.AdminPassword);

    private static async Task<int> CreateTicketAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/tickets", new
        {
            title = "Acceptance ticket",
            device = "EQ-030",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var ticket = await response.Content.ReadFromJsonAsync<Ticket>();
        Assert.NotNull(ticket);
        return ticket!.Id;
    }

    [Fact]
    public async Task Anonymous_GetTickets_Returns401()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/tickets");

        await ProblemAssert.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Employee_GetTickets_Returns200()
    {
        using var client = await EmployeeAsync();

        var response = await client.GetAsync("/api/tickets?page=1&pageSize=5");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<Ticket>>();
        Assert.NotNull(page);
        Assert.Equal(1, page!.Page);
        Assert.Equal(5, page.PageSize);
        Assert.True(page.Total >= 3);
    }

    [Fact]
    public async Task Employee_CreateTicket_Returns201AndLocation()
    {
        using var client = await EmployeeAsync();

        var response = await client.PostAsJsonAsync("/api/tickets", new
        {
            title = "Employee created",
            device = "EQ-031",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var ticket = await response.Content.ReadFromJsonAsync<Ticket>();
        Assert.NotNull(ticket);
        Assert.Equal("Open", ticket!.Status);
    }

    [Fact]
    public async Task Employee_UpdateTicket_Returns403()
    {
        using var client = await EmployeeAsync();

        var response = await client.PutAsJsonAsync("/api/tickets/1", new
        {
            title = "Employee edit",
            device = "EQ-001",
        });

        var problem = await ProblemAssert.AssertProblemAsync(response, StatusCodes.Status403Forbidden);
        Assert.Equal("权限不足", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Engineer_UpdateTicket_Returns200()
    {
        using var client = await EngineerAsync();

        var response = await client.PutAsJsonAsync("/api/tickets/1", new
        {
            title = "Engineer edit",
            device = "EQ-001",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var ticket = await response.Content.ReadFromJsonAsync<Ticket>();
        Assert.Equal("Engineer edit", ticket!.Title);
    }

    [Fact]
    public async Task Engineer_CloseTicket_Returns403()
    {
        using var employee = await EmployeeAsync();
        var ticketId = await CreateTicketAsync(employee);

        using var engineer = await EngineerAsync();
        var response = await engineer.PostAsync($"/api/tickets/{ticketId}/close", content: null);

        await ProblemAssert.AssertProblemAsync(response, StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task Admin_CloseTicket_Returns200_AndDuplicateCloseReturns409()
    {
        using var employee = await EmployeeAsync();
        var ticketId = await CreateTicketAsync(employee);

        using var admin = await AdminAsync();
        var closed = await admin.PostAsync($"/api/tickets/{ticketId}/close", content: null);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);

        var ticket = await closed.Content.ReadFromJsonAsync<Ticket>();
        Assert.Equal("Closed", ticket!.Status);

        var duplicate = await admin.PostAsync($"/api/tickets/{ticketId}/close", content: null);
        await ProblemAssert.AssertProblemAsync(duplicate, StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task Employee_GetHistory_ReturnsSeededHistory()
    {
        using var client = await EmployeeAsync();

        var response = await client.GetAsync("/api/tickets/3/history");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var history = document.RootElement;
        Assert.Equal(3, history.GetArrayLength());
        Assert.Equal("Closed", history[history.GetArrayLength() - 1].GetProperty("toStatus").GetString());
    }

    [Fact]
    public async Task CreateTicket_InvalidBody_ReturnsFieldLevelValidationErrors()
    {
        using var client = await EmployeeAsync();

        var response = await client.PostAsJsonAsync("/api/tickets", new
        {
            title = string.Empty,
            device = string.Empty,
        });

        var problem = await ProblemAssert.AssertProblemAsync(response, StatusCodes.Status400BadRequest);
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Title", out _));
        Assert.True(errors.TryGetProperty("Device", out _));
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = TestAuth.EmployeeUser,
            password = "Wrong#12345",
        });

        await ProblemAssert.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
    }
}
