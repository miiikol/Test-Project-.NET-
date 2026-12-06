using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Maintenance.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Maintenance.Api.Tests.IntegrationTests;

public sealed class SecurityTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public SecurityTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task TamperedToken_Returns401_WithBearerChallenge()
    {
        var token = await _factory.GetTokenAsync(TestAuth.EmployeeUser, TestAuth.EmployeePassword);
        var parts = token.Split('.');
        var payload = parts[1].ToCharArray();
        payload[0] = payload[0] == 'A' ? 'B' : 'A';
        var tampered = $"{parts[0]}.{new string(payload)}.{parts[2]}";

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tampered);

        var response = await client.GetAsync("/api/tickets");

        await ProblemAssert.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task SecurityHeaders_ArePresent_AndServerHeaderIsHidden()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/tickets");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task CorsPreflight_OnlyAllowsWhitelistedOrigin()
    {
        using var client = _factory.CreateClient();

        using var allowedRequest = new HttpRequestMessage(HttpMethod.Options, "/api/tickets");
        allowedRequest.Headers.Add("Origin", "http://localhost:5173");
        allowedRequest.Headers.Add("Access-Control-Request-Method", "GET");
        allowedRequest.Headers.Add("Access-Control-Request-Headers", "authorization");

        var allowed = await client.SendAsync(allowedRequest);
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
        Assert.Equal("http://localhost:5173", allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());

        using var deniedRequest = new HttpRequestMessage(HttpMethod.Options, "/api/tickets");
        deniedRequest.Headers.Add("Origin", "http://evil.example");
        deniedRequest.Headers.Add("Access-Control-Request-Method", "GET");

        var denied = await client.SendAsync(deniedRequest);
        Assert.False(denied.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task LoginRateLimit_Returns429WithRetryAfter()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var allowed = await client.PostAsJsonAsync("/api/auth/login", new
            {
                username = TestAuth.EmployeeUser,
                password = TestAuth.EmployeePassword,
            });
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        var limited = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = TestAuth.EmployeeUser,
            password = TestAuth.EmployeePassword,
        });

        await ProblemAssert.AssertProblemAsync(limited, StatusCodes.Status429TooManyRequests);
        Assert.Equal("60", limited.Headers.GetValues("Retry-After").Single());
    }
}
