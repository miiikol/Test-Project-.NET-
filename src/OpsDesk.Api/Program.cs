using System.Text;
using System.Text.Json.Serialization;
using OpsDesk.Api.Api;
using OpsDesk.Api.Data;
using OpsDesk.Api.Security;
using OpsDesk.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<DataverseDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=opsdesk.db"));
builder.Services.AddScoped<TicketService>();
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// OpsDesk（Week19）：JWT 配置；签名密钥只允许 User Secrets 或环境变量 Jwt__SigningKey 提供。
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer), "Jwt:Issuer 不能为空")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Audience 不能为空")
    .Validate(
        o => o.SigningKey.Length >= 32,
        "Jwt:SigningKey 至少需要 32 个字符，请通过 User Secrets 或环境变量 Jwt__SigningKey 配置")
    .Validate(o => o.ExpiryMinutes is >= 1 and <= 1440, "Jwt:ExpiryMinutes 必须在 1 到 1440 之间")
    .ValidateOnStart();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((bearer, jwtAccessor) =>
    {
        var jwt = jwtAccessor.Value;

        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        bearer.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.Headers.WWWAuthenticate = "Bearer";
                await Results.Problem(
                        title: "Unauthorized",
                        detail: "请先登录并在 Authorization 头中携带有效的 Bearer Token",
                        statusCode: StatusCodes.Status401Unauthorized,
                        extensions: new Dictionary<string, object?> { ["code"] = "unauthorized" })
                    .ExecuteAsync(context.HttpContext);
            },
            OnForbidden = async context =>
            {
                await Results.Problem(
                        title: "Forbidden",
                        detail: "当前账号没有执行该操作的权限",
                        statusCode: StatusCodes.Status403Forbidden,
                        extensions: new Dictionary<string, object?> { ["code"] = "forbidden" })
                    .ExecuteAsync(context.HttpContext);
            }
        };
    });

builder.Services.AddAuthorization();

// Week20：OpenAPI + Scalar（本地/演示用；JWT Bearer 安全方案写入文档，便于 /scalar/v1 手动输入 token）。
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, ct) =>
    {
        document.Info.Title = "OpsDesk API";
        document.Info.Version = "v2.5";
        document.Info.Description =
            "OpsDesk 设备维保工单闭环平台：POST /api/auth/login 获取 JWT 后，以 Authorization: Bearer <token> 访问 /api/*；/health 与登录匿名。";
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            ["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "先调用 POST /api/auth/login（username 为 EmployeeNo）获取 accessToken，再在 Authorize 中填入 token"
            }
        };
        document.Security = new List<OpenApiSecurityRequirement>
        {
            new()
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            }
        };
        return Task.CompletedTask;
    });
});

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

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "OpsDesk" }));
app.MapOpenApi();
app.MapScalarApiReference();
app.MapAuthEndpoints();
app.MapDataverseEndpoints();
app.MapExportEndpoints();

app.Run();

public partial class Program;
