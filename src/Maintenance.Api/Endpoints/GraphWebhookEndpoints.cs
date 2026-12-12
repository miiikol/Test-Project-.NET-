namespace Maintenance.Api.Endpoints;

public static class GraphWebhookEndpoints
{
    public static IEndpointRouteBuilder MapGraphWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        // Graph 变更通知的订阅校验：原样回写 validationToken，必须是 text/plain。
        app.MapPost("/api/graph/webhook", (HttpRequest request) =>
            {
                var validationToken = request.Query["validationToken"].ToString();

                return string.IsNullOrEmpty(validationToken)
                    ? Results.Accepted()
                    : Results.Text(validationToken, "text/plain");
            })
            .WithTags("Graph")
            .WithName("GraphWebhook")
            .WithSummary("Microsoft Graph 变更通知回调")
            .WithDescription("订阅校验时原样返回 validationToken；正常通知返回 202。")
            .AllowAnonymous();

        return app;
    }
}
