using Maintenance.Api.Infrastructure;
using Maintenance.Api.Models;
using Maintenance.Api.Services;
using Microsoft.Extensions.Options;

namespace Maintenance.Api.Endpoints;

public static class TicketEndpoints
{
    public static IEndpointRouteBuilder MapTicketEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tickets")
            .WithTags("Tickets");

        group.MapGet("", ListTickets)
            .WithName("ListTickets")
            .WithSummary("分页查询工单列表")
            .WithDescription("支持按状态、关键字筛选并分页返回；page 小于 1 或 pageSize 超出范围时返回 400。")
            .Produces<PagedResult<Ticket>>()
            .ProducesValidationProblem();

        group.MapGet("/{id:int}", GetTicketById)
            .WithName("GetTicketById")
            .WithSummary("获取工单详情")
            .WithDescription("按编号查询工单，不存在时返回 404 ProblemDetails。")
            .Produces<Ticket>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("", CreateTicket)
            .WithName("CreateTicket")
            .WithSummary("创建工单")
            .WithDescription("请求体字段校验失败时返回字段级 ValidationProblemDetails。")
            .Produces<Ticket>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .AddEndpointFilter<ValidationFilter<CreateTicketRequest>>();

        group.MapPut("/{id:int}", UpdateTicket)
            .WithName("UpdateTicket")
            .WithSummary("更新工单")
            .WithDescription("更新工单标题与设备；工单不存在返回 404，已关闭返回 409。")
            .Produces<Ticket>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AddEndpointFilter<ValidationFilter<UpdateTicketRequest>>();

        group.MapPost("/{id:int}/close", CloseTicket)
            .WithName("CloseTicket")
            .WithSummary("关闭工单")
            .WithDescription("将工单状态置为 Closed；不存在返回 404，重复关闭返回 409。")
            .Produces<Ticket>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static IResult ListTickets(
        ITicketService service,
        IOptions<TicketOptions> options,
        HttpContext http,
        string? status,
        string? keyword,
        int? page,
        int? pageSize)
    {
        var currentPage = page ?? 1;
        var currentPageSize = pageSize ?? options.Value.DefaultPageSize;

        var errors = new Dictionary<string, string[]>();

        if (currentPage < 1)
        {
            errors["page"] = ["page 必须大于等于 1"];
        }

        if (currentPageSize < 1 || currentPageSize > options.Value.MaxPageSize)
        {
            errors["pageSize"] = [$"pageSize 必须在 1 到 {options.Value.MaxPageSize} 之间"];
        }

        if (!string.IsNullOrWhiteSpace(status) && !TicketStatuses.IsValid(status))
        {
            errors["status"] = [$"status 仅支持 {string.Join(" / ", TicketStatuses.All)}"];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors, extensions: http.ProblemExtensions());
        }

        return Results.Ok(service.Query(status, keyword, currentPage, currentPageSize));
    }

    private static IResult GetTicketById(int id, ITicketService service, HttpContext http) =>
        service.GetById(id) is { } ticket
            ? Results.Ok(ticket)
            : TicketNotFound(http, id);

    private static IResult CreateTicket(CreateTicketRequest request, ITicketService service)
    {
        var ticket = service.Create(request);
        return Results.Created($"/api/tickets/{ticket.Id}", ticket);
    }

    private static IResult UpdateTicket(int id, UpdateTicketRequest request, ITicketService service, HttpContext http)
    {
        var result = service.Update(id, request);
        return result.Status switch
        {
            TicketOperationStatus.NotFound => TicketNotFound(http, id),
            TicketOperationStatus.Conflict => TicketClosed(http, result.Error),
            _ => Results.Ok(result.Ticket),
        };
    }

    private static IResult CloseTicket(int id, ITicketService service, HttpContext http)
    {
        var result = service.Close(id);
        return result.Status switch
        {
            TicketOperationStatus.NotFound => TicketNotFound(http, id),
            TicketOperationStatus.Conflict => TicketClosed(http, result.Error),
            _ => Results.Ok(result.Ticket),
        };
    }

    private static IResult TicketNotFound(HttpContext http, int id) =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "工单不存在",
            detail: $"未找到编号为 {id} 的工单。",
            extensions: http.ProblemExtensions());

    private static IResult TicketClosed(HttpContext http, string? detail) =>
        Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "工单已关闭",
            detail: detail ?? "工单已关闭，无法执行该操作。",
            extensions: http.ProblemExtensions());
}
