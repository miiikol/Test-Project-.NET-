using DataversePrototype.Data;

namespace DataversePrototype.Contracts;

public sealed record CreateTicketRequest(
    string Title,
    string Device,
    TicketPriority Priority = TicketPriority.Medium,
    Guid? RequesterId = null);

public sealed record UpdateTicketRequest(
    string? Title = null,
    string? Device = null,
    TicketPriority? Priority = null);

public sealed record AssignTicketRequest(Guid AssigneeId);

public sealed record ChangeStatusRequest(
    TicketStatus Status,
    DateTime? ClosedAt = null,
    string? Note = null);

public sealed record DecideApprovalRequest(
    ApprovalDecision Decision,
    Guid? ApprovalId = null,
    string? Comment = null);

public sealed record UserDto(
    Guid Id,
    string EmployeeNo,
    string Name,
    string Email,
    UserRole Role,
    string Department);

public sealed record TicketDto(
    Guid Id,
    int TicketNumber,
    string Title,
    string Device,
    string Department,
    TicketStatus Status,
    TicketPriority Priority,
    UserDto Requester,
    UserDto? Assignee,
    DateTime CreatedAt,
    DateTime? ClosedAt,
    bool ApprovalRequired);

public sealed record HistoryDto(
    Guid Id,
    HistoryAction Action,
    UserDto? ChangedBy,
    DateTime ChangedAt,
    string Note);

public sealed record ApprovalDto(
    Guid Id,
    Guid TicketId,
    UserDto Approver,
    ApprovalDecision Decision,
    string Comment,
    DateTime CreatedAt,
    DateTime? DecidedAt);

public sealed record TicketDetailDto(
    TicketDto Ticket,
    IReadOnlyList<HistoryDto> History,
    IReadOnlyList<ApprovalDto> Approvals);
