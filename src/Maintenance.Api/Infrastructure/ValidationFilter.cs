using System.ComponentModel.DataAnnotations;

namespace Maintenance.Api.Infrastructure;

/// <summary>
/// 对请求体模型执行 DataAnnotations 校验，失败时返回字段级 ValidationProblemDetails。
/// </summary>
public sealed class ValidationFilter<TModel> : IEndpointFilter where TModel : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var model = context.Arguments.OfType<TModel>().FirstOrDefault();
        if (model is null)
        {
            return await next(context);
        }

        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true))
        {
            var errors = results
                .SelectMany(result => (result.MemberNames.Any() ? result.MemberNames : ["request"])
                    .Select(member => new
                    {
                        Member = member,
                        Message = result.ErrorMessage ?? "输入无效",
                    }))
                .GroupBy(error => error.Member)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray());

            return Results.ValidationProblem(errors, extensions: context.HttpContext.ProblemExtensions());
        }

        return await next(context);
    }
}
