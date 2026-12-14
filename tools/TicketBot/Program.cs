using Microsoft.Agents.Hosting.AspNetCore;
using Microsoft.Extensions.Options;
using TicketBot.Api;
using TicketBot.Bot;
using TicketBot.Options;
using TicketBot.Proactive;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<TicketBotOptions>()
    .Bind(builder.Configuration.GetSection(TicketBotOptions.SectionName));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient();

builder.Services.AddSingleton<ITicketReader>(sp => new TicketApiClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient(),
    sp.GetRequiredService<IOptions<TicketBotOptions>>(),
    sp.GetRequiredService<TimeProvider>()));

builder.Services.AddSingleton<TicketBotResponder>();
builder.Services.AddSingleton<ConversationReferenceStore>();
builder.Services.AddSingleton<IProactiveChannel, AdapterProactiveChannel>();
builder.Services.AddSingleton<TicketTimeoutScanner>();
builder.Services.AddHostedService<TicketTimeoutWorker>();

// Agents SDK：注册 CloudAdapter 与 IAgent，默认映射 POST /api/messages。
builder.AddAgentDefaults().AddAgent<TicketBotAgent>();

var app = builder.Build();

// anonymous Playground 不需要 JWT 校验；真实 Teams 渠道应改为 requireAuth: true。
app.MapAgentEndpoints(requireAuth: false);

// 本地探活，便于 Playground / 脚本确认 Bot 已启动。
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();
