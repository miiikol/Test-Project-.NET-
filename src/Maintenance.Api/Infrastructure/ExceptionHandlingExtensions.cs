using Microsoft.AspNetCore.Diagnostics;

namespace Maintenance.Api.Infrastructure;

public static class ExceptionHandlingExtensions
{
    /// <summary>
    /// 未处理异常统一转换为 500 ProblemDetails，并在扩展字段中携带 traceId。
    /// </summary>
    public static IApplicationBuilder UseProblemDetailsExceptionHandler(this IApplicationBuilder app) =>
        app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
        {
            var traceId = context.GetTraceId();
            var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            var logger = context.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("Maintenance.Api.UnhandledException");

            logger.LogError(
                exception,
                "未处理异常 {Method} {Path}，TraceId={TraceId}",
                context.Request.Method,
                context.Request.Path.Value,
                traceId);

            // 使用 Results.Problem 以保证 Content-Type 为 application/problem+json。
            await Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "服务器内部错误",
                detail: "请求处理失败，请稍后重试。",
                instance: context.Request.Path.Value,
                extensions: context.ProblemExtensions())
                .ExecuteAsync(context);
        }));
}
