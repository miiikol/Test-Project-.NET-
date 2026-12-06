using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;

namespace Maintenance.Api.Tests.Infrastructure;

public static class TestAuth
{
    public const string EmployeeUser = "employee";
    public const string EmployeePassword = "Employee#123";
    public const string EngineerUser = "engineer";
    public const string EngineerPassword = "Engineer#123";
    public const string AdminUser = "admin";
    public const string AdminPassword = "Admin#123";

    public sealed record LoginResponse(string AccessToken, string TokenType, DateTime ExpiresAt, LoginUser User);

    public sealed record LoginUser(string Username, string Role);

    public static async Task<LoginResponse> LoginAsync(HttpClient client, string username, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(payload);
        Assert.False(string.IsNullOrWhiteSpace(payload!.AccessToken));

        return payload;
    }

    public static HttpClient CreateAuthenticatedClient(ApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
