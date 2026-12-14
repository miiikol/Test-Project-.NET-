using System.Text;
using System.Threading.RateLimiting;
using Maintenance.Api.Data;
using Maintenance.Api.Endpoints;
using Maintenance.Api.Graph;
using Maintenance.Api.Infrastructure;
using Maintenance.Api.Security;
using Maintenance.Api.Services;
using Maintenance.Api.SharePoint;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Graph;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Kiota.Abstractions.Authentication;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// 隐藏 Kestrel 默认的 Server 响应头，减少技术栈暴露。
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.AddOpenApi();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddPolicy("Default", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        }
    }));

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddOptions<TicketOptions>()
    .Bind(builder.Configuration.GetSection(TicketOptions.SectionName))
    .Validate(
        o => o.DefaultPageSize >= 1 && o.DefaultPageSize <= o.MaxPageSize,
        "TicketOptions 配置不合法：DefaultPageSize 必须在 1 到 MaxPageSize 之间")
    .Validate(
        o => o.MaxPageSize is >= 1 and <= 500,
        "TicketOptions 配置不合法：MaxPageSize 必须在 1 到 500 之间")
    .ValidateOnStart();

builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer), "Jwt:Issuer 不能为空")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Audience 不能为空")
    .Validate(
        o => o.SigningKey.Length >= 32,
        "Jwt:SigningKey 至少需要 32 个字符，请通过 User Secrets 或环境变量 Jwt__SigningKey 配置")
    .Validate(
        o => o.ExpiryMinutes is >= 1 and <= 1440,
        "Jwt:ExpiryMinutes 必须在 1 到 1440 之间")
    .ValidateOnStart();

builder.Services.AddScoped<ITicketService, EfTicketService>();
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddScoped<AuthService>();

// Graph 默认关闭：没有租户时不发起任何请求，工单创建与关闭走 NoOp。
builder.Services.AddOptions<GraphOptions>()
    .Bind(builder.Configuration.GetSection(GraphOptions.SectionName));

builder.Services.AddSingleton<GraphNotificationDeduplicator>();
builder.Services.AddSingleton<IGraphChangeNotificationHandler, NoOpGraphChangeNotificationHandler>();

var graphEnabled = builder.Configuration.GetValue("Graph:Enabled", false);
if (graphEnabled)
{
    builder.Services.AddOptions<GraphOptions>()
        .Validate(
            o => o.HasRequiredConfiguration,
            "Graph 已启用，但缺少 TenantId / ClientId / ClientSecret / MailSenderUserId / MailRecipient / WebhookUrl / WebhookClientState 配置")
        .ValidateOnStart();

    builder.Services.AddSingleton(sp =>
        new GraphHttpClient(GraphHttpClientFactory.Create(sp.GetRequiredService<IOptions<GraphOptions>>().Value)));

    builder.Services.AddSingleton(sp =>
        new GraphServiceClient(
            sp.GetRequiredService<GraphHttpClient>().Http,
            new AnonymousAuthenticationProvider(),
            GraphHttpClientFactory.BaseUrl));

    builder.Services.AddSingleton<GraphNotificationService>();
    builder.Services.AddSingleton<IGraphNotificationService>(sp => sp.GetRequiredService<GraphNotificationService>());
    builder.Services.AddSingleton<GraphEventReader>();
    builder.Services.AddSingleton(sp => new GraphBatchReader(sp.GetRequiredService<GraphHttpClient>().Http));
    builder.Services.AddSingleton(sp => new GraphSubscriptionService(
        sp.GetRequiredService<GraphHttpClient>().Http,
        sp.GetRequiredService<IOptions<GraphOptions>>().Value));
    builder.Services.AddSingleton<IGraphSubscriptionService>(sp => sp.GetRequiredService<GraphSubscriptionService>());
    builder.Services.AddHostedService<GraphSubscriptionHostedService>();
}
else
{
    builder.Services.AddSingleton<IGraphNotificationService, NoOpGraphNotificationService>();
    builder.Services.AddSingleton<IGraphSubscriptionService, NoOpGraphSubscriptionService>();
}

// SharePoint 归档默认关闭；开启时必须同时启用 Graph（共用应用凭据）。
builder.Services.AddOptions<SharePointOptions>()
    .Bind(builder.Configuration.GetSection(SharePointOptions.SectionName));

var sharePointEnabled = builder.Configuration.GetValue("SharePoint:Enabled", false);
if (sharePointEnabled)
{
    if (!graphEnabled)
    {
        throw new InvalidOperationException(
            "SharePoint 归档依赖 Graph 凭据，请同时设置 Graph:Enabled=true。");
    }

    builder.Services.AddOptions<SharePointOptions>()
        .Validate(
            o => o.HasRequiredConfiguration,
            "SharePoint 已启用，但 SiteId（或 SiteHostname + SitePath）、ListName、ChunkSizeBytes（320 KiB 倍数）配置不完整")
        .ValidateOnStart();

    builder.Services.AddSingleton<IArchiveDocumentRenderer, SimpleArchiveDocumentRenderer>();
    builder.Services.AddSingleton<ITicketAttachmentProvider, NoOpTicketAttachmentProvider>();
    builder.Services.AddSingleton(sp => new GraphSharePointArchiveService(
        sp.GetRequiredService<GraphHttpClient>().Http,
        sp.GetRequiredService<IOptions<SharePointOptions>>().Value,
        sp.GetRequiredService<IArchiveDocumentRenderer>(),
        sp.GetRequiredService<ITicketAttachmentProvider>()));
    builder.Services.AddSingleton<ISharePointArchiveService>(sp => sp.GetRequiredService<GraphSharePointArchiveService>());
}
else
{
    builder.Services.AddSingleton<ISharePointArchiveService, NoOpSharePointArchiveService>();
}

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

// 仅在明确配置时信任反向代理头（云端入口使用），避免直连时伪造 X-Forwarded-For。
var forwardedHeadersEnabled = builder.Configuration.GetValue("ForwardedHeaders:Enabled", false);
if (forwardedHeadersEnabled)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

        // 云平台代理地址不固定；前提是应用只能经由入口层访问。
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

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
            ClockSkew = TimeSpan.FromSeconds(30),
        };

        bearer.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                // 抑制默认 challenge，但保留 RFC 6750 规定的质询头。
                context.HandleResponse();
                context.Response.Headers.WWWAuthenticate = "Bearer";

                await Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "未认证",
                    detail: "请先登录并在 Authorization 头中携带有效的 Bearer Token。",
                    instance: context.Request.Path.Value,
                    extensions: context.HttpContext.ProblemExtensions())
                    .ExecuteAsync(context.HttpContext);
            },
            OnForbidden = async context =>
            {
                await Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "权限不足",
                    detail: "当前账号没有执行该操作的权限。",
                    instance: context.Request.Path.Value,
                    extensions: context.HttpContext.ProblemExtensions())
                    .ExecuteAsync(context.HttpContext);
            },
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Policies.EngineerOrAdmin, policy => policy.RequireRole(Roles.Engineer, Roles.Admin));
    options.AddPolicy(Policies.AdminOnly, policy => policy.RequireRole(Roles.Admin));
});

builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(Policies.LoginRateLimit, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));

    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";

        await Results.Problem(
            statusCode: StatusCodes.Status429TooManyRequests,
            title: "请求过于频繁",
            detail: "同一 IP 每分钟最多尝试登录 5 次，请稍后再试。",
            instance: context.HttpContext.Request.Path.Value,
            extensions: context.HttpContext.ProblemExtensions())
            .ExecuteAsync(context.HttpContext);
    };
});

var app = builder.Build();

// 显式记录「代码完成、能力未接入」的降级点，避免把 NoOp 误认为真实功能已生效。
var startupLogger = app.Services.GetRequiredService<ILoggerFactory>()
    .CreateLogger("Maintenance.Api.Startup");

if (graphEnabled)
{
    startupLogger.LogWarning(
        "Graph 已启用，但变更通知业务处理器为 NoOp：webhook 仅做 clientState 校验与去重。");
}

if (sharePointEnabled)
{
    startupLogger.LogWarning(
        "SharePoint 已启用，但附件来源为 NoOp（归档只含 HTML 与 PDF）；默认 PDF 仅支持 ASCII，中文会显示为 ?。");
}

// 必须在 HSTS、限流、鉴权之前执行，确保 RemoteIpAddress 与 Scheme 是真实客户端信息。
if (forwardedHeadersEnabled)
{
    app.UseForwardedHeaders();
}

// 演示账号只在 Development 或显式开启 Seed:DemoUsers 时写入；
// 生产环境走 Bootstrap 管理员，避免把固定测试密码带到公网。
var seedDemoUsers = app.Configuration.GetValue("Seed:DemoUsers", app.Environment.IsDevelopment());

await DbSeeder.InitializeAsync(app.Services, seedDemoUsers);

app.UseProblemDetailsExceptionHandler();
app.UseMiddleware<TraceIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.MapDevEndpoints();
}

// 容器/反向代理已终止 TLS 时可关闭，避免无意义的 307 跳转。
if (app.Configuration.GetValue("HttpsRedirection:Enabled", true))
{
    app.UseHttpsRedirection();
}

app.UseCors("Default");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapTicketEndpoints();
app.MapGraphWebhookEndpoints();
// 存活检查：进程能响应即可，不依赖数据库
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => false,
}).AllowAnonymous();

// 就绪检查：数据库可连接才返回 200，否则 503
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
}).AllowAnonymous();

app.Run();

// 供 WebApplicationFactory<Program> 使用。
public partial class Program;
