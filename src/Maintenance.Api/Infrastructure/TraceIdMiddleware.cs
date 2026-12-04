using System.Diagnostics;

namespace Maintenance.Api.Infrastructure;

/// <summary>
/// 为每个请求分配 TraceId，写入响应头 X-Trace-Id，并输出结构化访问日志。
/// </summary>
public sealed class TraceIdMiddleware
{
    public const string HeaderName = "X-Trace-Id";
    public const string ItemKey = "TraceId";

    private readonly RequestDelegate _next;
    private readonly ILogger<TraceIdMiddleware> _logger;

    public TraceIdMiddleware(RequestDelegate next, ILogger<TraceIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var traceId = ResolveTraceId(context);
        context.TraceIdentifier = traceId;
        context.Items[ItemKey] = traceId;
        context.Response.Headers[HeaderName] = traceId;

        var stopwatch = Stopwatch.StartNew();

        try
        {
            await _next(context);
        }
        finally
        {
            stopwatch.Stop();
            _logger.LogInformation(
                "HTTP {Method} {Path} => {StatusCode}，耗时 {ElapsedMs} ms，TraceId={TraceId}",
                context.Request.Method,
                context.Request.Path.Value,
                context.Response.StatusCode,
                stopwatch.ElapsedMilliseconds,
                traceId);
        }
    }

    private static string ResolveTraceId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(HeaderName, out var incoming) &&
            !string.IsNullOrWhiteSpace(incoming))
        {
            return incoming.ToString();
        }

        return Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
    }
}
