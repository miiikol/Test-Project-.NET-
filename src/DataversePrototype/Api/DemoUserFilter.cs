using DataversePrototype.Data;
using Microsoft.EntityFrameworkCore;

namespace DataversePrototype.Api;

/// <summary>
/// 本地演示身份过滤器：从 X-Demo-User 请求头解析种子用户，仅用于演示角色范围，不是生产认证。
/// </summary>
public sealed class DemoUserFilter : IEndpointFilter
{
    private const string UserItemKey = "DemoUser";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var header = context.HttpContext.Request.Headers["X-Demo-User"].ToString().Trim();
        if (string.IsNullOrEmpty(header))
        {
            return Results.Problem(
                title: "缺少演示身份请求头",
                detail: "请在请求中携带 X-Demo-User: employee | engineer | admin",
                statusCode: StatusCodes.Status401Unauthorized,
                extensions: new Dictionary<string, object?> { ["code"] = "demo_user_required" });
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<DataverseDbContext>();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.EmployeeNo == header);
        if (user is null)
        {
            return Results.Problem(
                title: "未知的演示身份",
                detail: "X-Demo-User 必须是种子用户 employee、engineer 或 admin",
                statusCode: StatusCodes.Status401Unauthorized,
                extensions: new Dictionary<string, object?> { ["code"] = "demo_user_unknown" });
        }

        context.HttpContext.Items[UserItemKey] = user;
        return await next(context);
    }

    public static MntUser GetActor(HttpContext http) =>
        http.Items[UserItemKey] as MntUser
        ?? throw new InvalidOperationException("DemoUserFilter 未执行：无法解析演示身份");
}
