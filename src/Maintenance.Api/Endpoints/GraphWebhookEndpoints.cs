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
            .WithDescription("订阅校验时原样返回 validationToken；正常通知校验 clientState 后去重并返回 202。")
            .AllowAnonymous();

        return app;
    }

    private static async Task<IResult> HandleAsync(
        HttpRequest request,
        IOptions<GraphOptions> options,
        GraphNotificationDeduplicator deduplicator,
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

            var expectedState = options.Value.WebhookClientState;

            foreach (var notification in notifications.EnumerateArray())
            {
                var clientState = notification.TryGetProperty("clientState", out var stateElement)
                    ? stateElement.GetString()
                    : null;

                // 生产环境必须配置 clientState；为空时视为未启用校验（仅本地开发）。
                if (!string.IsNullOrEmpty(expectedState)
                    && !string.Equals(clientState, expectedState, StringComparison.Ordinal))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "clientState 校验失败",
                        detail: "通知来源不可信，已拒绝处理。");
                }

                var key = BuildDeduplicationKey(notification);
                if (key is not null)
                {
                    deduplicator.TryAdd(key);
                }
            }
        }

        return Results.Accepted();
    }

    private static string? BuildDeduplicationKey(JsonElement notification)
    {
        var subscriptionId = ReadString(notification, "subscriptionId");
        var resource = ReadString(notification, "resource");
        var changeType = ReadString(notification, "changeType");

        if (subscriptionId is null && resource is null && changeType is null)
        {
            return null;
        }

        return $"{subscriptionId}|{resource}|{changeType}";
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) ? value.GetString() : null;
}
