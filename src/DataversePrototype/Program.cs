using System.Text.Json.Serialization;
using DataversePrototype.Api;
using DataversePrototype.Data;
using DataversePrototype.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<DataverseDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=dataverse-prototype.db"));
builder.Services.AddScoped<TicketService>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// 原型启动即执行 EF Core 迁移（Database.Migrate）并写入幂等种子；无云端依赖。
// 生产环境应由发布/DBA 流程单独执行迁移，不在应用启动时自动跑。
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DataverseDbContext>();
    db.Database.Migrate();
    PrototypeSeeder.Seed(db);
}

// 统一把业务规则异常映射为 ProblemDetails（400/403/404/409）。
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (TicketRuleException ex)
    {
        var statusCode = ex.Kind switch
        {
            TicketRuleError.Validation => StatusCodes.Status400BadRequest,
            TicketRuleError.Forbidden => StatusCodes.Status403Forbidden,
            TicketRuleError.NotFound => StatusCodes.Status404NotFound,
            TicketRuleError.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };
        context.Response.StatusCode = statusCode;
        await Results.Problem(
                title: ex.Kind.ToString(),
                detail: ex.Message,
                statusCode: statusCode,
                extensions: new Dictionary<string, object?> { ["code"] = ex.Code ?? ex.Kind.ToString().ToLowerInvariant() })
            .ExecuteAsync(context);
    }
    catch (DbUpdateConcurrencyException)
    {
        context.Response.StatusCode = StatusCodes.Status409Conflict;
        await Results.Problem(
                title: nameof(DbUpdateConcurrencyException),
                detail: "并发冲突：数据已被其他请求更新，请刷新后重试",
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["code"] = "concurrency_conflict" })
            .ExecuteAsync(context);
    }
});

// 最小审批工作台：访问项目 wwwroot 下的原生静态页 /demo.html（不引前端框架）。
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/", () => Results.Redirect("/demo.html"));

app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "DataversePrototype" }));
app.MapDataverseEndpoints();

app.Run();

public partial class Program;
