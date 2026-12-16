using DataversePrototype.Contracts;
using DataversePrototype.Data;
using DataversePrototype.Services;

namespace DataversePrototype.Api;

public static class TicketEndpoints
{
    public static void MapDataverseEndpoints(this WebApplication app)
    {
        // Week19：所有 /api/*（除 /api/auth/login）都要求 Bearer JWT；不再接受 X-Demo-User 演示头。
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/users", async (HttpContext http, TicketService service, CancellationToken ct) =>
            Results.Ok(await service.GetUsersAsync(CurrentUser.GetUserId(http), ct)));

        api.MapGet("/tickets", async (
            HttpContext http,
            TicketService service,
            TicketStatus? status,
            TicketPriority? priority,
            CancellationToken ct) =>
            Results.Ok(await service.GetTicketsAsync(CurrentUser.GetUserId(http), status, priority, ct)));

        api.MapGet("/tickets/{id:guid}", async (HttpContext http, TicketService service, Guid id, CancellationToken ct) =>
            Results.Ok(await service.GetTicketAsync(CurrentUser.GetUserId(http), id, ct)));

        api.MapGet("/tickets/{id:guid}/history", async (HttpContext http, TicketService service, Guid id, CancellationToken ct) =>
            Results.Ok(await service.GetHistoryAsync(CurrentUser.GetUserId(http), id, ct)));

        api.MapGet("/tickets/{id:guid}/approvals", async (HttpContext http, TicketService service, Guid id, CancellationToken ct) =>
            Results.Ok(await service.GetApprovalsAsync(CurrentUser.GetUserId(http), id, ct)));

        api.MapPost("/tickets", async (
            HttpContext http,
            TicketService service,
            CreateTicketRequest request,
            CancellationToken ct) =>
        {
            var created = await service.CreateAsync(CurrentUser.GetUserId(http), request, ct);
            return Results.Created($"/api/tickets/{created.Ticket.Id}", created);
        });

        api.MapPut("/tickets/{id:guid}", async (
            HttpContext http,
            TicketService service,
            Guid id,
            UpdateTicketRequest request,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateAsync(CurrentUser.GetUserId(http), id, request, ct)));

        api.MapPost("/tickets/{id:guid}/assign", async (
            HttpContext http,
            TicketService service,
            Guid id,
            AssignTicketRequest request,
            CancellationToken ct) =>
            Results.Ok(await service.AssignAsync(CurrentUser.GetUserId(http), id, request, ct)));

        api.MapPost("/tickets/{id:guid}/status", async (
            HttpContext http,
            TicketService service,
            Guid id,
            ChangeStatusRequest request,
            CancellationToken ct) =>
            Results.Ok(await service.ChangeStatusAsync(CurrentUser.GetUserId(http), id, request, ct)));

        api.MapPost("/tickets/{id:guid}/approvals", async (
            HttpContext http,
            TicketService service,
            Guid id,
            DecideApprovalRequest request,
            CancellationToken ct) =>
            Results.Ok(await service.DecideApprovalAsync(CurrentUser.GetUserId(http), id, request, ct)));

        api.MapPost("/tickets/{id:guid}/approvals/resubmit", async (
            HttpContext http,
            TicketService service,
            Guid id,
            CancellationToken ct) =>
            Results.Ok(await service.ResubmitApprovalAsync(CurrentUser.GetUserId(http), id, ct)));
    }
}
