using System.Net;
using System.Net.Http.Json;
using OpsDesk.Api.Contracts;
using OpsDesk.Api.Data;
using Xunit;

namespace OpsDesk.Tests;

/// <summary>
/// Week22 安全与可靠性加固：
/// - Seed__DemoUsers / OpenApi__Enabled 开关（Production 默认关闭，Development 默认开启）；
/// - /api/auth/login 按 IP 限流（5 次/分钟，超限 429 ProblemDetails code=rate_limited）；
/// - 写操作失败后的原子性（单次 SaveChanges 隐式事务，无部分历史/版本变化）。
/// </summary>
public sealed class OpsHardeningTests
{
    [Fact]
    public async Task Production_WithoutSeedFlag_DoesNotCreateDemoAccounts()
    {
        using var factory = new PrototypeApiFactory("Production");
        using var client = TestAuth.CreateAnonymousClient(factory);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin", PrototypeSeeder.GetDevPassword("admin")),
            TestAuth.JsonOptions);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("invalid_credentials", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Production_WithSeedDemoUsersTrue_SeedsDemoAccountsAndTickets()
    {
        using var factory = new PrototypeApiFactory(
            "Production",
            new Dictionary<string, string?> { ["Seed:DemoUsers"] = "true" });
        using var admin = await TestAuth.CreateAuthenticatedClientAsync(factory, "admin");

        var tickets = await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions);

        Assert.Equal(8, tickets!.Count);
    }

    [Fact]
    public async Task Development_DefaultsToSeededDemoAccounts()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await TestAuth.CreateAuthenticatedClientAsync(factory, "admin");

        var tickets = await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions);

        Assert.Equal(8, tickets!.Count);
    }

    [Fact]
    public async Task Production_Default_DisablesOpenApiAndScalarButKeepsHealthAnonymous()
    {
        using var factory = new PrototypeApiFactory("Production");
        using var client = TestAuth.CreateAnonymousClient(factory);

        var openApi = await client.GetAsync("/openapi/v1.json");
        var scalar = await client.GetAsync("/scalar/v1");
        var health = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.NotFound, openApi.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, scalar.StatusCode);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task Production_WithOpenApiEnabledTrue_ServesDocsAndScalar()
    {
        using var factory = new PrototypeApiFactory(
            "Production",
            new Dictionary<string, string?> { ["OpenApi:Enabled"] = "true" });
        using var client = TestAuth.CreateAnonymousClient(factory);

        var openApi = await client.GetAsync("/openapi/v1.json");
        var scalar = await client.GetAsync("/scalar/v1");

        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        var json = await openApi.Content.ReadAsStringAsync();
        Assert.Contains("OpsDesk API", json);
        Assert.Contains("securitySchemes", json);
        Assert.Equal(HttpStatusCode.OK, scalar.StatusCode);
        Assert.Contains("text/html", scalar.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public async Task Development_WithOpenApiEnabledFalse_DisablesDocs()
    {
        using var factory = new PrototypeApiFactory(
            "Development",
            new Dictionary<string, string?> { ["OpenApi:Enabled"] = "false" });
        using var client = TestAuth.CreateAnonymousClient(factory);

        var openApi = await client.GetAsync("/openapi/v1.json");
        var scalar = await client.GetAsync("/scalar/v1");

        Assert.Equal(HttpStatusCode.NotFound, openApi.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, scalar.StatusCode);
    }

    [Fact]
    public async Task Login_RateLimit_AllowsFiveRequestsPerMinute_ThenReturns429Problem()
    {
        using var factory = new PrototypeApiFactory();
        using var client = TestAuth.CreateAnonymousClient(factory);

        // 前 4 次错误密码 → 401；第 5 次正确密码仍可正常登录（不破坏正常登录）。
        for (var i = 0; i < 4; i++)
        {
            var wrong = await client.PostAsJsonAsync(
                "/api/auth/login",
                new LoginRequest("admin", "Wrong#Password"),
                TestAuth.JsonOptions);
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        var valid = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin", PrototypeSeeder.GetDevPassword("admin")),
            TestAuth.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);

        // 第 6 次超限 → 429 ProblemDetails + code=rate_limited。
        var limited = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin", PrototypeSeeder.GetDevPassword("admin")),
            TestAuth.JsonOptions);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("application/problem+json", limited.Content.Headers.ContentType?.ToString());
        var body = await limited.Content.ReadAsStringAsync();
        Assert.Contains("rate_limited", body);
        Assert.Contains("429", body);

        var again = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin", PrototypeSeeder.GetDevPassword("admin")),
            TestAuth.JsonOptions);
        Assert.Equal(HttpStatusCode.TooManyRequests, again.StatusCode);
    }

    [Fact]
    public async Task Login_RateLimit_PermitLimitIsConfigurable_AndAllEightDemoAccountsCanLogin()
    {
        using var factory = new PrototypeApiFactory(
            "Development",
            new Dictionary<string, string?>
            {
                ["Seed:DemoProfile"] = "rich",
                ["Auth:LoginRateLimit:PermitLimit"] = "8"
            });
        using var client = TestAuth.CreateAnonymousClient(factory);

        var accounts = new[]
        {
            "admin", "admin2", "engineer", "engineer2", "engineer3", "employee", "employee2", "employee3"
        };
        foreach (var account in accounts)
        {
            var response = await client.PostAsJsonAsync(
                "/api/auth/login",
                new LoginRequest(account, PrototypeSeeder.GetDevPassword(account)),
                TestAuth.JsonOptions);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // 第 9 次超过配置值 8 → 429 rate_limited。
        var limited = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin", PrototypeSeeder.GetDevPassword("admin")),
            TestAuth.JsonOptions);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("rate_limited", await limited.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task FailedWrite_ClosePendingHigh_IsAtomic_NoPartialHistoryOrVersionChange()
    {
        using var factory = new PrototypeApiFactory();
        using var admin = await TestAuth.CreateAuthenticatedClientAsync(factory, "admin");

        var tickets = await admin.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions);
        var ticket1 = tickets!.Single(t => t.TicketNumber == 1);
        var before = await admin.GetFromJsonAsync<TicketDetailDto>($"/api/tickets/{ticket1.Id}", TestAuth.JsonOptions);
        Assert.Equal(TicketStatus.Open, before!.Ticket.Status);
        Assert.Equal(TicketPriority.High, before.Ticket.Priority);

        var close = await admin.PostAsJsonAsync(
            $"/api/tickets/{ticket1.Id}/status",
            new ChangeStatusRequest(TicketStatus.Closed, Version: before.Ticket.Version),
            TestAuth.JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, close.StatusCode);
        Assert.Contains("approval_pending", await close.Content.ReadAsStringAsync());

        var after = await admin.GetFromJsonAsync<TicketDetailDto>($"/api/tickets/{ticket1.Id}", TestAuth.JsonOptions);
        Assert.NotNull(after);
        Assert.Equal(before.Ticket.Version, after!.Ticket.Version);
        Assert.Equal(TicketStatus.Open, after.Ticket.Status);
        Assert.Null(after.Ticket.ClosedAt);
        Assert.Equal(before.History.Count, after.History.Count);
        Assert.Equal(before.Approvals.Count, after.Approvals.Count);
        Assert.Equal(ApprovalDecision.Pending, Assert.Single(after.Approvals).Decision);
    }
}
