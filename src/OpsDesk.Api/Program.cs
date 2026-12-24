using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using OpsDesk.Api.Api;
using OpsDesk.Api.Data;
using OpsDesk.Api.Security;
using OpsDesk.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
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

// Week22 安全边界：登录按 IP 固定窗口限流（默认 5 次/分钟），超限返回 429 ProblemDetails（code=rate_limited）。
// Week24：默认值保持 5 次/分钟；本地多账号演示可在 run-local-demo.ps1 中显式调高（Auth__LoginRateLimit__PermitLimit=100）。
// 本地单机演示足够；生产多实例/反向代理场景需改为分布式限流并配置可信代理头。
const string LoginRateLimitPolicy = "login";
var loginRateLimitPermit = builder.Configuration.GetValue("Auth:LoginRateLimit:PermitLimit", 5);
if (loginRateLimitPermit <= 0)
{
    loginRateLimitPermit = 5;
}
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(LoginRateLimitPolicy, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = loginRateLimitPermit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
        }

        await Results.Problem(
                title: "Too Many Requests",
                detail: "登录请求过于频繁，请稍后再试",
                statusCode: StatusCodes.Status429TooManyRequests,
                extensions: new Dictionary<string, object?> { ["code"] = "rate_limited" })
            .ExecuteAsync(context.HttpContext);
    };
});

// Week20：OpenAPI + Scalar（本地/演示用；JWT Bearer 安全方案写入文档，便于 /scalar/v1 手动输入 token）。
// Week22：仅当 OpenApi__Enabled=true 或环境为 Development（默认开启）时才映射端点，Production 默认关闭。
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

// Week22 安全边界：演示账号只在 Development（默认）或显式 Seed__DemoUsers=true 时写入；
// Production 默认不创建任何演示账号，需由部署方以显式开关或后续初始化流程提供账号。
var seedDemoUsers = builder.Configuration.GetValue("Seed:DemoUsers", builder.Environment.IsDevelopment());
// Week24 丰富演示档：Seed:DemoProfile=rich 时在基础 8 条工单之上追加 #9–#24（跨部门/多审批状态）；
// 默认 base 保持 8 条基线，供 PAD 对账、E2E 与演示视频使用。
var seedDemoProfile = (builder.Configuration.GetValue("Seed:DemoProfile", PrototypeSeeder.BaseProfile) ?? PrototypeSeeder.BaseProfile)
    .Trim()
    .ToLowerInvariant();
// Week22 安全边界：OpenAPI/Scalar 文档默认仅在 Development 开启，Production 默认不暴露。
var openApiEnabled = builder.Configuration.GetValue("OpenApi:Enabled", builder.Environment.IsDevelopment());

var app = builder.Build();

// 启动即执行 EF Core 迁移（Database.Migrate）；种子是否写入由 seedDemoUsers 决定（见上）。
// 生产环境应由发布/DBA 流程单独评估迁移执行方式。
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DataverseDbContext>();
    db.Database.Migrate();
    if (seedDemoUsers)
    {
        PrototypeSeeder.Seed(db);
        if (seedDemoProfile == PrototypeSeeder.RichProfile)
        {
            PrototypeSeeder.SeedRichDemo(db);
        }
    }
}

// Week22：启动日志显式说明两项安全开关状态，便于容器/生产环境排查（不输出任何密钥或口令）。
app.Logger.LogInformation(
    "OpsDesk 安全开关：Seed:DemoUsers={SeedDemoUsers}（演示种子仅在 Development 默认开启），Seed:DemoProfile={SeedDemoProfile}，LoginRateLimit={LoginRateLimit}/min，OpenApi:Enabled={OpenApiEnabled}（OpenAPI/Scalar 仅在 Development 默认开启）",
    seedDemoUsers,
    seedDemoProfile,
    loginRateLimitPermit,
    openApiEnabled);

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

// 新版前端（apps/opsdesk-web 构建产物托管在 wwwroot/app，hash 路由）：/app 补斜杠以便静态默认页命中。
// 注意用精确路径判断，避免把 /app/ 也重定向造成循环。
app.Use(async (context, next) =>
{
    if (string.Equals(context.Request.Path.Value, "/app", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.Redirect("/app/");
        return;
    }

    await next();
});

// 最小审批工作台：访问项目 wwwroot 下的原生静态页 /demo.html（不引前端框架）。
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/", () => Results.Redirect("/demo.html"));

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "OpsDesk" }));
if (openApiEnabled)
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapAuthEndpoints();
app.MapDataverseEndpoints();
app.MapExportEndpoints();

app.Run();

public partial class Program;
