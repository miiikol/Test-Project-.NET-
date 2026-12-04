using Maintenance.Api.Infrastructure;
using Maintenance.Api.Models;
using Maintenance.Api.Services;
using Microsoft.Extensions.Options;

namespace Maintenance.Api.Endpoints;

public static class TicketEndpoints
{
    public static IEndpointRouteBuilder MapTicketEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tickets");

        group.MapGet("", ListTickets)
            .WithName("ListTickets");

        group.MapGet("/{id:int}", GetTicketById)
            .WithName("GetTicketById");

        group.MapPost("", CreateTicket)
            .WithName("CreateTicket")
            .AddEndpointFilter<ValidationFilter<CreateTicketRequest>>();

        group.MapPut("/{id:int}", UpdateTicket)
            .WithName("UpdateTicket")
            .AddEndpointFilter<ValidationFilter<UpdateTicketRequest>>();

        group.MapPost("/{id:int}/close", CloseTicket)
            .WithName("CloseTicket");

        return app;
    }

    private static IResult ListTickets(
        ITicketService service,
        IOptions<TicketOptions> options,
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
            return Results.ValidationProblem(errors);
        }

        return Results.Ok(service.Query(status, keyword, currentPage, currentPageSize));
    }

    private static IResult GetTicketById(int id, ITicketService service) =>
        service.GetById(id) is { } ticket
            ? Results.Ok(ticket)
            : TicketNotFound(id);

    private static IResult CreateTicket(CreateTicketRequest request, ITicketService service)
    {
        var ticket = service.Create(request);
        return Results.Created($"/api/tickets/{ticket.Id}", ticket);
    }

    private static IResult UpdateTicket(int id, UpdateTicketRequest request, ITicketService service)
    {
        var result = service.Update(id, request);
        return result.Status switch
        {
            TicketOperationStatus.NotFound => TicketNotFound(id),
            TicketOperationStatus.Conflict => TicketClosed(result.Error),
            _ => Results.Ok(result.Ticket),
        };
    }

    private static IResult CloseTicket(int id, ITicketService service)
    {
        var result = service.Close(id);
        return result.Status switch
        {
            TicketOperationStatus.NotFound => TicketNotFound(id),
            TicketOperationStatus.Conflict => TicketClosed(result.Error),
            _ => Results.Ok(result.Ticket),
        };
    }

    private static IResult TicketNotFound(int id) =>
        Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "工单不存在",
            detail: $"未找到编号为 {id} 的工单。");

    private static IResult TicketClosed(string? detail) =>
        Results.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "工单已关闭",
            detail: detail ?? "工单已关闭，无法执行该操作。");
}
