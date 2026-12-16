using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DataversePrototype.Contracts;
using DataversePrototype.Data;

namespace DataversePrototype.Tests;

/// <summary>测试用真实登录：POST /api/auth/login 获取 JWT 并设置 Authorization: Bearer。</summary>
internal static class TestAuth
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static HttpClient CreateAnonymousClient(PrototypeApiFactory factory) => factory.CreateClient();

    public static async Task<HttpClient> CreateAuthenticatedClientAsync(PrototypeApiFactory factory, string employeeNo)
    {
        var client = factory.CreateClient();
        var login = await LoginAsync(client, employeeNo);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    public static async Task<LoginResponse> LoginAsync(HttpClient client, string username, string? password = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(username, password ?? PrototypeSeeder.GetDevPassword(username)),
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions))!;
    }
}
