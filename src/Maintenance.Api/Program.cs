using Maintenance.Api.Data;
using Maintenance.Api.Endpoints;
using Maintenance.Api.Infrastructure;
using Maintenance.Api.Services;
using Maintenance.Api.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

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

builder.Services.AddScoped<ITicketService, EfTicketService>();
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

var app = builder.Build();

await DbSeeder.InitializeAsync(app.Services, app.Environment.IsDevelopment());

app.UseProblemDetailsExceptionHandler();
app.UseMiddleware<TraceIdMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.MapDevEndpoints();
}

app.UseHttpsRedirection();

app.MapTicketEndpoints();

app.Run();
