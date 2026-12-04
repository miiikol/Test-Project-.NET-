using Maintenance.Api.Infrastructure;
using Maintenance.Api.Models;
using Maintenance.Api.Security;
using Maintenance.Api.Services;

namespace Maintenance.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth")
            .WithTags("Auth");

        group.MapPost("/login", LoginAsync)
            .WithName("Login")
            .WithSummary("用户登录")
            .WithDescription("使用用户名与密码换取 JWT 访问令牌；同一 IP 每分钟最多 5 次尝试。")
            .AllowAnonymous()
            .RequireRateLimiting(Policies.LoginRateLimit)
            .Produces<LoginResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .AddEndpointFilter<ValidationFilter<LoginRequest>>();

        return app;
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        AuthService authService,
        HttpContext http,
        CancellationToken ct)
    {
        var result = await authService.LoginAsync(request.Username.Trim(), request.Password, ct);
        if (result is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "登录失败",
                detail: "用户名或密码错误。",
                extensions: http.ProblemExtensions());
        }

        return Results.Ok(new LoginResponse(
            result.AccessToken,
            "Bearer",
            result.ExpiresAt,
            new LoginUser(result.Username, result.Role)));
    }
}
