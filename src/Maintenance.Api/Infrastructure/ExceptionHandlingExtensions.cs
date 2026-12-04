using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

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

            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";

            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "服务器内部错误",
                Detail = "请求处理失败，请稍后重试。",
                Instance = context.Request.Path,
                Extensions = { ["traceId"] = traceId },
            });
        }));
}
