using System.Security.Claims;
using Maintenance.Api.Graph;
using Maintenance.Api.Infrastructure;
using Maintenance.Api.Models;
using Maintenance.Api.Security;
using Maintenance.Api.Services;
using Maintenance.Api.SharePoint;
using Microsoft.Extensions.Options;

namespace Maintenance.Api.Endpoints;

public static class TicketEndpoints
{
    public static IEndpointRouteBuilder MapTicketEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tickets")
            .WithTags("Tickets")
            .RequireAuthorization();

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

        group.MapGet("/{id:int}/history", GetTicketHistory)
            .WithName("GetTicketHistory")
            .WithSummary("查询工单状态历史")
            .WithDescription("返回工单的状态变更记录；工单不存在时返回 404 ProblemDetails。")
            .Produces<IReadOnlyList<TicketStatusHistoryItem>>()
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
            .RequireAuthorization(Policies.EngineerOrAdmin)
            .AddEndpointFilter<ValidationFilter<UpdateTicketRequest>>();

        group.MapPost("/{id:int}/close", CloseTicket)
            .WithName("CloseTicket")
            .WithSummary("关闭工单")
            .WithDescription("将工单状态置为 Closed 并记录状态历史；不存在返回 404，重复关闭返回 409。")
            .Produces<Ticket>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(Policies.AdminOnly);

        return app;
    }

    private static async Task<IResult> ListTickets(
        ITicketService service,
        IOptions<TicketOptions> options,
        HttpContext http,
        string? status,
        string? keyword,
        int? page,
        int? pageSize,
        CancellationToken ct)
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

        var result = await service.QueryAsync(status, keyword, currentPage, currentPageSize, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetTicketById(
        int id,
        ITicketService service,
        HttpContext http,
        CancellationToken ct) =>
        await service.GetByIdAsync(id, ct) is { } ticket
            ? Results.Ok(ticket)
            : TicketNotFound(http, id);

    private static async Task<IResult> GetTicketHistory(
        int id,
        ITicketService service,
        HttpContext http,
        CancellationToken ct) =>
        await service.GetHistoryAsync(id, ct) is { } history
            ? Results.Ok(history)
            : TicketNotFound(http, id);

    private static async Task<IResult> CreateTicket(
        CreateTicketRequest request,
        ITicketService service,
        IGraphNotificationService notifications,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var ticket = await service.CreateAsync(request, ct);

        // 通知是尽力而为：Graph 失败不能影响工单创建结果。
        try
        {
            await notifications.NotifyTicketCreatedAsync(ticket, ct);
        }
        catch (Exception ex)
        {
            loggerFactory
                .CreateLogger("Maintenance.Api.Endpoints.TicketEndpoints")
                .LogWarning(ex, "工单 {TicketId} 已创建，但 Graph 通知失败。", ticket.Id);
        }

        return Results.Created($"/api/tickets/{ticket.Id}", ticket);
    }

    private static async Task<IResult> UpdateTicket(
        int id,
        UpdateTicketRequest request,
        ITicketService service,
        HttpContext http,
        CancellationToken ct)
    {
        var result = await service.UpdateAsync(id, request, ct);
        return result.Status switch
        {
            TicketOperationStatus.NotFound => TicketNotFound(http, id),
            TicketOperationStatus.Conflict => TicketClosed(http, result.Error),
            _ => Results.Ok(result.Ticket),
        };
    }

    private static async Task<IResult> CloseTicket(
        int id,
        ITicketService service,
        ISharePointArchiveService archiveService,
        ILoggerFactory loggerFactory,
        HttpContext http,
        CancellationToken ct)
    {
        var result = await service.CloseAsync(id, ct);
        return result.Status switch
        {
            TicketOperationStatus.NotFound => TicketNotFound(http, id),
            TicketOperationStatus.Conflict => TicketClosed(http, result.Error),
            _ => await CloseAndArchiveAsync(result, archiveService, loggerFactory, http, ct),
        };
    }

    private static async Task<IResult> CloseAndArchiveAsync(
        TicketOperationResult result,
        ISharePointArchiveService archiveService,
        ILoggerFactory loggerFactory,
        HttpContext http,
        CancellationToken ct)
    {
        var ticket = result.Ticket!;
        var closedBy = http.User.FindFirstValue(ClaimTypes.Name)
                       ?? http.User.Identity?.Name
                       ?? "unknown";

        // 归档是尽力而为：SharePoint 失败不能把已完成的关闭操作变成错误。
        try
        {
            await archiveService.ArchiveClosedTicketAsync(ticket, closedBy, DateTimeOffset.UtcNow, ct);
        }
        catch (Exception ex)
        {
            loggerFactory
                .CreateLogger("Maintenance.Api.Endpoints.TicketEndpoints")
                .LogWarning(ex, "工单 {TicketId} 已关闭，但 SharePoint 归档失败。", ticket.Id);
        }

        return Results.Ok(ticket);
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
