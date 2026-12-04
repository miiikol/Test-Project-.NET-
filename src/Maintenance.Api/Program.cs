using System.Text;
using System.Threading.RateLimiting;
using Maintenance.Api.Data;
using Maintenance.Api.Endpoints;
using Maintenance.Api.Infrastructure;
using Maintenance.Api.Security;
using Maintenance.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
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
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/problem+json";
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "未认证",
                    Detail = "请先登录并在 Authorization 头中携带有效的 Bearer Token。",
                    Instance = context.Request.Path,
                    Extensions = { ["traceId"] = context.HttpContext.GetTraceId() },
                });
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json";
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "权限不足",
                    Detail = "当前账号没有执行该操作的权限。",
                    Instance = context.Request.Path,
                    Extensions = { ["traceId"] = context.HttpContext.GetTraceId() },
                });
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
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/problem+json";
        context.HttpContext.Response.Headers.RetryAfter = "60";

        await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "请求过于频繁",
            Detail = "同一 IP 每分钟最多尝试登录 5 次，请稍后再试。",
            Instance = context.HttpContext.Request.Path,
            Extensions = { ["traceId"] = context.HttpContext.GetTraceId() },
        }, cancellationToken: ct);
    };
});

var app = builder.Build();

await DbSeeder.InitializeAsync(app.Services, app.Environment.IsDevelopment());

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

app.UseHttpsRedirection();

app.UseCors("Default");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapTicketEndpoints();

app.Run();
