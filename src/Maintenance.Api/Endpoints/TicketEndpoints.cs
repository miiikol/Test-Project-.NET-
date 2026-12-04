using Maintenance.Api.Models;
using Maintenance.Api.Services;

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
            .WithName("CreateTicket");

        return app;
    }

    private static IResult ListTickets(string? status, ITicketService service) =>
        Results.Ok(service.Query(status));

    private static IResult GetTicketById(int id, ITicketService service) =>
        service.GetById(id) is { } ticket
            ? Results.Ok(ticket)
            : Results.NotFound(new { message = $"工单 {id} 不存在" });

    private static IResult CreateTicket(CreateTicketRequest request, ITicketService service)
    {
        var ticket = service.Create(request);
        return Results.Created($"/api/tickets/{ticket.Id}", ticket);
    }
}
