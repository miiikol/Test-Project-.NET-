using System.Text.Json;
using Maintenance.Api.Graph;
using Microsoft.Extensions.Options;

namespace Maintenance.Api.Endpoints;

public static class GraphWebhookEndpoints
{
    public static IEndpointRouteBuilder MapGraphWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/graph/webhook", HandleAsync)
            .WithTags("Graph")
            .WithName("GraphWebhook")
            .WithSummary("Microsoft Graph 变更通知回调")
            .WithDescription("订阅校验时原样返回 validationToken；通知必须校验 clientState，去重后交给处理器。")
            .AllowAnonymous();

        return app;
    }

    private static async Task<IResult> HandleAsync(
        HttpRequest request,
        IOptions<GraphOptions> options,
        GraphNotificationDeduplicator deduplicator,
        IGraphChangeNotificationHandler handler,
        CancellationToken ct)
    {
        // Graph 订阅校验要求 10 秒内原样返回 token，且必须是 text/plain。
        var validationToken = request.Query["validationToken"].ToString();
        if (!string.IsNullOrEmpty(validationToken))
        {
            return Results.Text(validationToken, "text/plain");
        }

        if (request.ContentLength is 0 or null)
        {
            return Results.Accepted();
        }

        var expectedState = options.Value.WebhookClientState;
        if (string.IsNullOrEmpty(expectedState))
        {
            // fail-closed：没有配置校验串时拒绝处理通知，避免接受伪造来源。
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Webhook 未配置校验",
                detail: "Graph:WebhookClientState 为空，拒绝处理变更通知。");
        }

        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "通知格式非法",
                detail: "请求体不是有效的 JSON。");
        }

        using (document)
        {
            if (!document.RootElement.TryGetProperty("value", out var notifications)
                || notifications.ValueKind != JsonValueKind.Array)
            {
                return Results.Accepted();
            }

            foreach (var notification in notifications.EnumerateArray())
            {
                var clientState = notification.TryGetProperty("clientState", out var stateElement)
                    ? stateElement.GetString()
                    : null;

                if (!string.Equals(clientState, expectedState, StringComparison.Ordinal))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "clientState 校验失败",
                        detail: "通知来源不可信，已拒绝处理。");
                }

                var key = BuildDeduplicationKey(notification);
                if (key is not null && !deduplicator.TryAdd(key))
                {
                    // 重复通知直接跳过，不交给处理器。
                    continue;
                }

                await handler.HandleAsync(notification, ct);
            }
        }

        return Results.Accepted();
    }

    private static string? BuildDeduplicationKey(JsonElement notification)
    {
        var subscriptionId = ReadString(notification, "subscriptionId");
        var resource = ReadString(notification, "resource");
        var changeType = ReadString(notification, "changeType");
        // 同一 resource 下会连续产生多个事件，必须把通知 id / resourceData.id 纳入 key。
        var eventId = ReadString(notification, "id")
                      ?? ReadNestedString(notification, "resourceData", "id");

        if (eventId is null && subscriptionId is null && resource is null && changeType is null)
        {
            return null;
        }

        return $"{subscriptionId}|{changeType}|{resource}|{eventId}";
    }

    private static string? ReadNestedString(JsonElement element, string parentName, string propertyName) =>
        element.TryGetProperty(parentName, out var parent) && parent.ValueKind == JsonValueKind.Object
            ? ReadString(parent, propertyName)
            : null;

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) ? value.GetString() : null;
}
