using DataversePrototype.Contracts;
using DataversePrototype.Data;
using DataversePrototype.Services;

namespace DataversePrototype.Api;

public static class TicketEndpoints
{
    public static void MapDataverseEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api").AddEndpointFilter<DemoUserFilter>();

        api.MapGet("/users", async (HttpContext http, TicketService service, CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.GetUsersAsync(actor.Id, ct));
        });

        api.MapGet("/tickets", async (
            HttpContext http,
            TicketService service,
            TicketStatus? status,
            TicketPriority? priority,
            CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.GetTicketsAsync(actor.Id, status, priority, ct));
        });

        api.MapGet("/tickets/{id:guid}", async (HttpContext http, TicketService service, Guid id, CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.GetTicketAsync(actor.Id, id, ct));
        });

        api.MapGet("/tickets/{id:guid}/history", async (HttpContext http, TicketService service, Guid id, CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.GetHistoryAsync(actor.Id, id, ct));
        });

        api.MapGet("/tickets/{id:guid}/approvals", async (HttpContext http, TicketService service, Guid id, CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.GetApprovalsAsync(actor.Id, id, ct));
        });

        api.MapPost("/tickets", async (
            HttpContext http,
            TicketService service,
            CreateTicketRequest request,
            CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            var created = await service.CreateAsync(actor.Id, request, ct);
            return Results.Created($"/api/tickets/{created.Ticket.Id}", created);
        });

        api.MapPut("/tickets/{id:guid}", async (
            HttpContext http,
            TicketService service,
            Guid id,
            UpdateTicketRequest request,
            CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.UpdateAsync(actor.Id, id, request, ct));
        });

        api.MapPost("/tickets/{id:guid}/assign", async (
            HttpContext http,
            TicketService service,
            Guid id,
            AssignTicketRequest request,
            CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.AssignAsync(actor.Id, id, request, ct));
        });

        api.MapPost("/tickets/{id:guid}/status", async (
            HttpContext http,
            TicketService service,
            Guid id,
            ChangeStatusRequest request,
            CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.ChangeStatusAsync(actor.Id, id, request, ct));
        });

        api.MapPost("/tickets/{id:guid}/approvals", async (
            HttpContext http,
            TicketService service,
            Guid id,
            DecideApprovalRequest request,
            CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.DecideApprovalAsync(actor.Id, id, request, ct));
        });

        api.MapPost("/tickets/{id:guid}/approvals/resubmit", async (
            HttpContext http,
            TicketService service,
            Guid id,
            CancellationToken ct) =>
        {
            var actor = DemoUserFilter.GetActor(http);
            return Results.Ok(await service.ResubmitApprovalAsync(actor.Id, id, ct));
        });
    }
}
