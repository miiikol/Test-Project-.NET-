using DataversePrototype.Contracts;
using DataversePrototype.Services;

namespace DataversePrototype.Api;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", LoginAsync).AllowAnonymous();
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        AuthService authService,
        CancellationToken ct)
    {
        var username = request.Username?.Trim() ?? string.Empty;
        if (username.Length == 0 || username.Length > 50 || string.IsNullOrEmpty(request.Password) || request.Password.Length > 100)
        {
            return Results.Problem(
                title: nameof(TicketRuleError.Validation),
                detail: "请输入用户名和密码（Username 为 EmployeeNo，长度 1-50；Password 长度 1-100）",
                statusCode: StatusCodes.Status400BadRequest,
                extensions: new Dictionary<string, object?> { ["code"] = "validation" });
        }

        var result = await authService.LoginAsync(username, request.Password, ct);
        if (result is null)
        {
            return Results.Problem(
                title: "Unauthorized",
                detail: "用户名或密码错误",
                statusCode: StatusCodes.Status401Unauthorized,
                extensions: new Dictionary<string, object?> { ["code"] = "invalid_credentials" });
        }

        var user = result.User;
        return Results.Ok(new LoginResponse(
            result.AccessToken,
            "Bearer",
            result.ExpiresAt,
            new LoginUser(user.EmployeeNo, user.Name, user.Role.ToString(), user.Department)));
    }
}
