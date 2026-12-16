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

// 原型启动即建库（EnsureCreated）并写入种子；无云端依赖。
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DataverseDbContext>();
    db.Database.EnsureCreated();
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
                extensions: new Dictionary<string, object?> { ["code"] = ex.Kind.ToString().ToLowerInvariant() })
            .ExecuteAsync(context);
    }
});

app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "DataversePrototype" }));
app.MapDataverseEndpoints();

app.Run();

public partial class Program;
