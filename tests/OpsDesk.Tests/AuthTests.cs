using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using OpsDesk.Api.Contracts;
using OpsDesk.Api.Data;
using OpsDesk.Api.Security;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace OpsDesk.Tests;

/// <summary>Week19 OpsDesk 真实登录：JWT/PBKDF2、401/403、角色范围与工作台登录契约。</summary>
public sealed class AuthTests
{
    [Fact]
    public async Task Login_Admin_ReturnsJwtWithExpectedClaimsAndUser()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin", PrototypeSeeder.GetDevPassword("admin")),
            TestAuth.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(TestAuth.JsonOptions);
        Assert.NotNull(login);
        Assert.Equal("Bearer", login!.TokenType);
        Assert.Equal("admin", login.User.EmployeeNo);
        Assert.Equal("王敏", login.User.Name);
        Assert.Equal("Admin", login.User.Role);
        Assert.Equal("Facility", login.User.Department);
        Assert.True(login.ExpiresAt > DateTime.UtcNow);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(login.AccessToken);
        Assert.Equal("Admin", jwt.Claims.Single(c => c.Type == ClaimTypes.Role).Value);
        Assert.Equal("admin", jwt.Claims.Single(c => c.Type == ClaimTypes.Name).Value);
        Assert.True(Guid.TryParse(jwt.Claims.Single(c => c.Type == ClaimTypes.NameIdentifier).Value, out _));
        Assert.Equal("Facility", jwt.Claims.Single(c => c.Type == "department").Value);
        Assert.Equal(PrototypeApiFactory.TestIssuer, jwt.Issuer);
        Assert.Contains(PrototypeApiFactory.TestAudience, jwt.Audiences);
    }

    [Fact]
    public async Task Login_EmployeeAndEngineer_ReturnExpectedRolesAndDepartments()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var employeeLogin = await TestAuth.LoginAsync(client, "employee");
        Assert.Equal("Employee", employeeLogin.User.Role);
        Assert.Equal("Production", employeeLogin.User.Department);

        var engineerLogin = await TestAuth.LoginAsync(client, "engineer");
        Assert.Equal("Engineer", engineerLogin.User.Role);
        Assert.Equal("Facility", engineerLogin.User.Department);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401InvalidCredentials()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin", "Wrong#Password"),
            TestAuth.JsonOptions);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("invalid_credentials", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_UnknownUsername_Returns401InvalidCredentials()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("nobody", "Whatever#123"),
            TestAuth.JsonOptions);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("invalid_credentials", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_MissingUsernameOrPassword_Returns400Validation()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var missingUsername = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("   ", "Admin#123"),
            TestAuth.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, missingUsername.StatusCode);
        Assert.Contains("validation", await missingUsername.Content.ReadAsStringAsync());

        var missingPassword = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin", ""),
            TestAuth.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, missingPassword.StatusCode);
        Assert.Contains("validation", await missingPassword.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Api_WithoutToken_Returns401ProblemWithWwwAuthenticate()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.Contains("unauthorized", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Api_RejectsDemoUserHeaderOnly_With401()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Demo-User", "admin");

        var response = await client.GetAsync("/api/tickets");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Api_WithTamperedOrExpiredToken_Returns401()
    {
        using var factory = new PrototypeApiFactory();
        using var anonymous = factory.CreateClient();
        var employeeLogin = await TestAuth.LoginAsync(anonymous, "employee");

        using var tamperedClient = factory.CreateClient();
        tamperedClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", employeeLogin.AccessToken + "tampered");
        var tampered = await tamperedClient.GetAsync("/api/tickets");
        Assert.Equal(HttpStatusCode.Unauthorized, tampered.StatusCode);

        var expiredToken = CreateExpiredToken(Guid.NewGuid(), "employee", UserRole.Employee);
        using var expiredClient = factory.CreateClient();
        expiredClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", expiredToken);
        var expired = await expiredClient.GetAsync("/api/tickets");
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task TokenIdentity_WinsOverDemoHeader_EmployeeSeesOnlyOwnTickets()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await TestAuth.CreateAuthenticatedClientAsync(factory, "employee");
        // 即使伪造演示头，也必须以 JWT 身份为准（演示头不再生效）。
        employee.DefaultRequestHeaders.Add("X-Demo-User", "admin");

        var tickets = await employee.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions);

        Assert.NotNull(tickets);
        Assert.Equal(4, tickets!.Count);
        Assert.All(tickets, t => Assert.Equal("employee", t.Requester.EmployeeNo));
    }

    [Fact]
    public async Task Employee_CannotApprove_Returns403()
    {
        using var factory = new PrototypeApiFactory();
        using var employee = await TestAuth.CreateAuthenticatedClientAsync(factory, "employee");
        var tickets = (await employee.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions))!;
        var ticket1 = tickets.Single(t => t.TicketNumber == 1);

        var response = await employee.PostAsJsonAsync(
            $"/api/tickets/{ticket1.Id}/approvals",
            new DecideApprovalRequest(ApprovalDecision.Approved),
            TestAuth.JsonOptions);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("forbidden", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Engineer_CannotClose_Returns403()
    {
        using var factory = new PrototypeApiFactory();
        using var engineer = await TestAuth.CreateAuthenticatedClientAsync(factory, "engineer");
        var tickets = (await engineer.GetFromJsonAsync<List<TicketDto>>("/api/tickets", TestAuth.JsonOptions))!;
        var ticket2 = tickets.Single(t => t.TicketNumber == 2);

        var response = await engineer.PostAsJsonAsync(
            $"/api/tickets/{ticket2.Id}/status",
            new ChangeStatusRequest(TicketStatus.Closed),
            TestAuth.JsonOptions);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("只有 Admin 可以关闭工单", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Workbench_ContainsLoginContract_SessionStorageAndBearer()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/demo.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("OpsDesk", html);
        Assert.Contains("login-form", html);
        Assert.Contains("type=\"password\"", html);
        Assert.Contains("/api/auth/login", html);
        Assert.Contains("sessionStorage", html);
        Assert.Contains("Authorization", html);
        Assert.Contains("Bearer ", html);
        Assert.Contains("approval_pending", html);
        Assert.DoesNotContain("X-Demo-User", html);
    }

    [Fact]
    public async Task Workbench_ContainsProductDashboard_RoleHintsExportAndExpiryNotice()
    {
        using var factory = new PrototypeApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/demo.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("id=\"overview\"", html);
        Assert.Contains("id=\"stat-high\"", html);
        Assert.Contains("id=\"stat-approval\"", html);
        Assert.Contains("id=\"stat-visible\"", html);
        Assert.Contains("id=\"stat-role\"", html);
        Assert.Contains("id=\"action-hint\"", html);
        Assert.Contains("id=\"btn-export\"", html);
        Assert.Contains("导出 CSV", html);
        Assert.Contains("/api/exports/tickets.csv", html);
        Assert.Contains("登录已过期，请重新登录", html);
        Assert.DoesNotContain("<script src=", html);
    }

    [Fact]
    public void PasswordHasher_HashAndVerify_RoundTrip()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var hash = hasher.Hash("Secret#123");

        Assert.StartsWith("PBKDF2$", hash);
        Assert.DoesNotContain("Secret#123", hash);
        Assert.True(hasher.Verify("Secret#123", hash));
        Assert.False(hasher.Verify("Wrong#123", hash));
        Assert.False(hasher.Verify("Secret#123", "not-a-valid-hash"));
    }

    private static string CreateExpiredToken(Guid userId, string employeeNo, UserRole role)
    {
        var now = DateTime.UtcNow;
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, employeeNo),
            new Claim(ClaimTypes.Role, role.ToString())
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PrototypeApiFactory.TestSigningKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: PrototypeApiFactory.TestIssuer,
            audience: PrototypeApiFactory.TestAudience,
            claims: claims,
            notBefore: now.AddMinutes(-20),
            expires: now.AddMinutes(-10),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
