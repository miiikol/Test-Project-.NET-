namespace Maintenance.Api.Infrastructure;

public static class HttpContextExtensions
{
    public static string GetTraceId(this HttpContext context) =>
        context.Items.TryGetValue(TraceIdMiddleware.ItemKey, out var value) && value is string traceId
            ? traceId
            : context.TraceIdentifier;

    public static IDictionary<string, object?> ProblemExtensions(this HttpContext context) =>
        new Dictionary<string, object?> { ["traceId"] = context.GetTraceId() };
}
