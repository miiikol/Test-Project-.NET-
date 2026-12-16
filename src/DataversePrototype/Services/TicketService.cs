using DataversePrototype.Contracts;
using DataversePrototype.Data;
using Microsoft.EntityFrameworkCore;

namespace DataversePrototype.Services;

/// <summary>
/// 工单领域服务：BR-01 / BR-02 / BR-03（v2.1 含字段级权限、部门范围、审批↔关闭联动、High 降级取消审批）、
/// 历史记录、审批与角色范围查询。规则违背抛 <see cref="TicketRuleException"/>，由 API 层统一转成 ProblemDetails（400/403/404/409）。
/// </summary>
public sealed class TicketService(DataverseDbContext db)
{
    public async Task<IReadOnlyList<UserDto>> GetUsersAsync(CancellationToken ct = default)
    {
        var users = await db.Users.AsNoTracking().OrderBy(u => u.EmployeeNo).ToListAsync(ct);
        return users.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<TicketDto>> GetTicketsAsync(
        Guid actorId,
        TicketStatus? status = null,
        TicketPriority? priority = null,
        CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        var query = db.Tickets.AsNoTracking()
            .Include(t => t.Requester)
            .Include(t => t.Assignee)
            .AsQueryable();

        query = ApplyScope(query, actor);
        if (status is not null)
        {
            query = query.Where(t => t.Status == status);
        }

        if (priority is not null)
        {
            query = query.Where(t => t.Priority == priority);
        }

        var tickets = await query.OrderBy(t => t.TicketNumber).ToListAsync(ct);
        return tickets.Select(ToDto).ToList();
    }

    public async Task<TicketDetailDto> GetTicketAsync(Guid actorId, Guid ticketId, CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        var ticket = await QueryDetail().FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw NotFound($"工单 {ticketId} 不存在");

        if (!CanView(actor, ticket))
        {
            throw Forbidden("当前演示身份无权查看该工单");
        }

        return ToDetailDto(ticket);
    }

    public async Task<IReadOnlyList<HistoryDto>> GetHistoryAsync(Guid actorId, Guid ticketId, CancellationToken ct = default) =>
        (await GetTicketAsync(actorId, ticketId, ct)).History;

    public async Task<IReadOnlyList<ApprovalDto>> GetApprovalsAsync(Guid actorId, Guid ticketId, CancellationToken ct = default) =>
        (await GetTicketAsync(actorId, ticketId, ct)).Approvals;

    public async Task<TicketDetailDto> CreateAsync(Guid actorId, CreateTicketRequest request, CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        var title = request.Title?.Trim() ?? string.Empty;
        var device = request.Device?.Trim() ?? string.Empty;
        if (title.Length == 0)
        {
            throw Validation("标题不能为空");
        }

        if (title.Length > 100)
        {
            throw Validation("标题不能超过 100 个字符");
        }

        if (device.Length == 0)
        {
            throw Validation("设备不能为空");
        }

        if (device.Length > 50)
        {
            throw Validation("设备不能超过 50 个字符");
        }

        // v2.1 范围一致：Employee 只能为自己创建工单。
        if (actor.Role == UserRole.Employee && request.RequesterId is Guid requestedRequesterId && requestedRequesterId != actor.Id)
        {
            throw Forbidden("Employee 只能为自己创建工单");
        }

        var requester = request.RequesterId is Guid requesterId
            ? await RequireUserAsync(requesterId, ct)
            : actor;
        var now = DateTime.UtcNow;
        var nextNumber = (await db.Tickets.MaxAsync(t => (int?)t.TicketNumber, ct) ?? 0) + 1;

        var ticket = new MntTicket
        {
            TicketNumber = nextNumber,
            Title = title,
            Device = device,
            Department = requester.Department,
            Status = TicketStatus.Open,
            Priority = request.Priority,
            RequesterId = requester.Id,
            CreatedAt = now,
            ApprovalRequired = false
        };
        db.Tickets.Add(ticket);
        db.Histories.Add(new MntTicketHistory
        {
            TicketId = ticket.Id,
            Action = HistoryAction.Created,
            ChangedById = actor.Id,
            ChangedAt = now,
            Note = "创建工单"
        });

        // BR-03：创建时 High + Open → 标记需审批并生成 Pending 审批记录。
        if (ticket.Priority == TicketPriority.High)
        {
            await EnsureApprovalAsync(ticket, now, ct);
            db.Histories.Add(new MntTicketHistory
            {
                TicketId = ticket.Id,
                Action = HistoryAction.Commented,
                ChangedById = actor.Id,
                ChangedAt = now.AddMilliseconds(1),
                Note = "BR-03：High + Open 已触发审批"
            });
        }

        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(ticket.Id, ct);
    }

    public async Task<TicketDetailDto> UpdateAsync(
        Guid actorId,
        Guid ticketId,
        UpdateTicketRequest request,
        CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        var ticket = await db.Tickets
            .Include(t => t.Requester)
            .FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw NotFound($"工单 {ticketId} 不存在");

        if (actor.Role == UserRole.Employee && ticket.RequesterId != actor.Id)
        {
            throw Forbidden("Employee 只能修改自己创建的工单");
        }

        if (actor.Role == UserRole.Engineer && !CanView(actor, ticket))
        {
            throw Forbidden("Engineer 只能操作本部门的未闭环工单");
        }

        var newTitle = request.Title?.Trim() ?? ticket.Title;
        var newDevice = request.Device?.Trim() ?? ticket.Device;
        var newPriority = request.Priority ?? ticket.Priority;

        if (newTitle.Length == 0)
        {
            throw Validation("标题不能为空");
        }

        if (newTitle.Length > 100)
        {
            throw Validation("标题不能超过 100 个字符");
        }

        if (newDevice.Length == 0)
        {
            throw Validation("设备不能为空");
        }

        if (newDevice.Length > 50)
        {
            throw Validation("设备不能超过 50 个字符");
        }

        // 字段级权限 v2.1：Employee 只能改自己未关闭工单的 Title / Device，改 Priority → 403。
        if (actor.Role == UserRole.Employee && newPriority != ticket.Priority)
        {
            throw Forbidden("Employee 只能修改未关闭工单的标题和设备，不能修改优先级");
        }

        if (newTitle == ticket.Title && newDevice == ticket.Device && newPriority == ticket.Priority)
        {
            return await LoadDetailAsync(ticket.Id, ct);
        }

        // BR-01：已关闭工单禁止修改标题 / 设备 / 优先级（负责人锁定在 AssignAsync 校验）。
        if (ticket.Status == TicketStatus.Closed)
        {
            throw Conflict("BR-01：已关闭工单不允许修改标题、设备或优先级");
        }

        var previousPriority = ticket.Priority;
        var downgradedFromHigh = previousPriority == TicketPriority.High && newPriority != TicketPriority.High;
        if (downgradedFromHigh && actor.Role != UserRole.Admin)
        {
            throw Forbidden("只有 Admin 可以把 High 工单降级并取消审批");
        }

        var now = DateTime.UtcNow;
        var changes = new List<string>();
        if (newTitle != ticket.Title)
        {
            changes.Add($"标题→{newTitle}");
            ticket.Title = newTitle;
        }

        if (newDevice != ticket.Device)
        {
            changes.Add($"设备→{newDevice}");
            ticket.Device = newDevice;
        }

        if (newPriority != ticket.Priority)
        {
            changes.Add($"优先级 {ticket.Priority}→{newPriority}");
            ticket.Priority = newPriority;
        }

        if (downgradedFromHigh)
        {
            // v2.1：High 降级为 Medium/Low → 清空 ApprovalRequired、取消 Pending 审批、写历史。
            ticket.ApprovalRequired = false;
            var pendingApprovals = await db.Approvals
                .Where(a => a.TicketId == ticket.Id && a.Decision == ApprovalDecision.Pending)
                .ToListAsync(ct);
            foreach (var pending in pendingApprovals)
            {
                pending.Decision = ApprovalDecision.Cancelled;
                pending.DecidedAt = now;
            }

            changes.Add($"取消审批（Pending→Cancelled，共 {pendingApprovals.Count} 条）");
        }
        else if (ticket.Status == TicketStatus.Open && ticket.Priority == TicketPriority.High)
        {
            // BR-03：Open 状态下把优先级升为 High 同样触发审批。
            await EnsureApprovalAsync(ticket, now, ct);
        }

        db.Histories.Add(new MntTicketHistory
        {
            TicketId = ticket.Id,
            Action = HistoryAction.Commented,
            ChangedById = actor.Id,
            ChangedAt = now,
            Note = $"更新工单：{string.Join("；", changes)}"
        });
        if (downgradedFromHigh)
        {
            db.Histories.Add(new MntTicketHistory
            {
                TicketId = ticket.Id,
                Action = HistoryAction.Commented,
                ChangedById = actor.Id,
                ChangedAt = now.AddMilliseconds(1),
                Note = $"v2.1：High 降级为 {ticket.Priority}，已清空 ApprovalRequired 并取消待审批"
            });
        }

        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(ticket.Id, ct);
    }

    public async Task<TicketDetailDto> AssignAsync(
        Guid actorId,
        Guid ticketId,
        AssignTicketRequest request,
        CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        if (actor.Role == UserRole.Employee)
        {
            throw Forbidden("只有 Engineer / Admin 可以分配工单");
        }

        var ticket = await db.Tickets
            .Include(t => t.Requester)
            .FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw NotFound($"工单 {ticketId} 不存在");
        if (actor.Role == UserRole.Engineer && !CanView(actor, ticket))
        {
            throw Forbidden("Engineer 只能操作本部门的未闭环工单");
        }

        if (ticket.Status == TicketStatus.Closed)
        {
            throw Conflict("BR-01：工单已关闭，不允许修改负责人");
        }

        if (request.AssigneeId == Guid.Empty)
        {
            throw Validation("AssigneeId 不能为空");
        }

        var assignee = await db.Users.FirstOrDefaultAsync(u => u.Id == request.AssigneeId, ct)
            ?? throw Validation("指定的负责人不存在");
        if (assignee.Role == UserRole.Employee)
        {
            throw Validation("负责人必须是 Engineer 或 Admin");
        }

        ticket.AssigneeId = assignee.Id;
        db.Histories.Add(new MntTicketHistory
        {
            TicketId = ticket.Id,
            Action = HistoryAction.Assigned,
            ChangedById = actor.Id,
            ChangedAt = DateTime.UtcNow,
            Note = $"分配给 {assignee.Name}"
        });
        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(ticket.Id, ct);
    }

    public async Task<TicketDetailDto> ChangeStatusAsync(
        Guid actorId,
        Guid ticketId,
        ChangeStatusRequest request,
        CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        var ticket = await db.Tickets
            .Include(t => t.Requester)
            .FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw NotFound($"工单 {ticketId} 不存在");
        if (actor.Role == UserRole.Engineer && !CanView(actor, ticket))
        {
            throw Forbidden("Engineer 只能操作本部门的未闭环工单");
        }

        if (request.Status == ticket.Status)
        {
            throw Conflict($"工单已处于 {ticket.Status} 状态");
        }

        var previous = ticket.Status;
        var now = DateTime.UtcNow;

        if (previous == TicketStatus.Closed)
        {
            // BR-04（简化）：仅 Admin 可重开，重开时清空 ClosedAt。
            if (actor.Role != UserRole.Admin)
            {
                throw Forbidden("只有 Admin 可以重开已关闭工单");
            }

            if (request.Status == TicketStatus.InProgress && ticket.AssigneeId is null)
            {
                throw Validation("BR-02：InProgress 状态必须有负责人");
            }

            ticket.Status = request.Status;
            ticket.ClosedAt = null;
        }
        else if (request.Status == TicketStatus.Closed)
        {
            if (actor.Role != UserRole.Admin)
            {
                throw Forbidden("只有 Admin 可以关闭工单");
            }

            // v2.1 审批↔关闭联动：Pending / Rejected 的 High 工单不能关闭，必须 Approved。
            if (ticket.ApprovalRequired)
            {
                var latestApproval = await db.Approvals.AsNoTracking()
                    .Where(a => a.TicketId == ticket.Id)
                    .OrderByDescending(a => a.CreatedAt)
                    .FirstOrDefaultAsync(ct);
                if (latestApproval is null || latestApproval.Decision != ApprovalDecision.Approved)
                {
                    throw Conflict("审批未通过（Pending / Rejected）的 High 工单不能关闭，需先审批通过");
                }
            }

            if (request.ClosedAt == default(DateTime))
            {
                throw Validation("ClosedAt 不能为默认时间");
            }

            // BR-01：Closed 必须有 ClosedAt；未显式传入时取当前 UTC 时间。
            ticket.Status = TicketStatus.Closed;
            ticket.ClosedAt = request.ClosedAt ?? now;
        }
        else
        {
            if (actor.Role == UserRole.Employee)
            {
                throw Forbidden("只有 Engineer / Admin 可以变更工单状态");
            }

            // BR-02：InProgress 必须有负责人。
            if (request.Status == TicketStatus.InProgress && ticket.AssigneeId is null)
            {
                throw Validation("BR-02：InProgress 状态必须有负责人");
            }

            ticket.Status = request.Status;
        }

        var action = ticket.Status == TicketStatus.Closed ? HistoryAction.Closed : HistoryAction.StatusChanged;
        var note = string.IsNullOrWhiteSpace(request.Note)
            ? $"状态 {previous} → {ticket.Status}"
            : request.Note.Trim();
        db.Histories.Add(new MntTicketHistory
        {
            TicketId = ticket.Id,
            Action = action,
            ChangedById = actor.Id,
            ChangedAt = now,
            Note = note
        });
        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(ticket.Id, ct);
    }

    public async Task<TicketDetailDto> DecideApprovalAsync(
        Guid actorId,
        Guid ticketId,
        DecideApprovalRequest request,
        CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        if (actor.Role != UserRole.Admin)
        {
            throw Forbidden("只有 Admin 可以审批");
        }

        if (request.Decision is not (ApprovalDecision.Approved or ApprovalDecision.Rejected))
        {
            throw Validation("审批决定必须是 Approved 或 Rejected");
        }

        var ticket = await db.Tickets.Include(t => t.Approvals).FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw NotFound($"工单 {ticketId} 不存在");

        var approval = request.ApprovalId is Guid approvalId
            ? ticket.Approvals.FirstOrDefault(a => a.Id == approvalId)
            : ticket.Approvals
                .Where(a => a.Decision == ApprovalDecision.Pending)
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefault();

        if (approval is null)
        {
            throw NotFound("未找到匹配的审批记录");
        }

        if (approval.Decision != ApprovalDecision.Pending)
        {
            throw Conflict("该审批已处理，不能重复审批");
        }

        var now = DateTime.UtcNow;
        var comment = request.Comment?.Trim();
        approval.Decision = request.Decision;
        approval.DecidedAt = now;
        approval.ApproverId = actor.Id;
        if (!string.IsNullOrWhiteSpace(comment))
        {
            approval.Comment = comment;
        }

        var decisionText = request.Decision == ApprovalDecision.Approved ? "通过" : "驳回";
        db.Histories.Add(new MntTicketHistory
        {
            TicketId = ticket.Id,
            Action = HistoryAction.Commented,
            ChangedById = actor.Id,
            ChangedAt = now,
            Note = string.IsNullOrWhiteSpace(comment) ? $"审批{decisionText}" : $"审批{decisionText}：{comment}"
        });
        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(ticket.Id, ct);
    }

    /// <summary>v2.1：Admin 可对最新审批为 Rejected 的 High 工单重新发起审批，生成新的 Pending 记录。</summary>
    public async Task<TicketDetailDto> ResubmitApprovalAsync(Guid actorId, Guid ticketId, CancellationToken ct = default)
    {
        var actor = await RequireUserAsync(actorId, ct);
        if (actor.Role != UserRole.Admin)
        {
            throw Forbidden("只有 Admin 可以重新发起审批");
        }

        var ticket = await db.Tickets.Include(t => t.Approvals).FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw NotFound($"工单 {ticketId} 不存在");
        if (ticket.Status == TicketStatus.Closed)
        {
            throw Conflict("工单已关闭，不能重新发起审批");
        }

        if (!ticket.ApprovalRequired)
        {
            throw Conflict("当前工单不需要审批");
        }

        var latest = ticket.Approvals.OrderByDescending(a => a.CreatedAt).FirstOrDefault();
        if (latest is null || latest.Decision != ApprovalDecision.Rejected)
        {
            throw Conflict("只有最新审批为 Rejected 时才能重新发起审批");
        }

        var now = DateTime.UtcNow;
        var createdAt = latest.CreatedAt >= now ? latest.CreatedAt.AddMilliseconds(1) : now;
        db.Approvals.Add(new MntApproval
        {
            TicketId = ticket.Id,
            ApproverId = latest.ApproverId,
            Decision = ApprovalDecision.Pending,
            Comment = "重新发起审批",
            CreatedAt = createdAt
        });
        db.Histories.Add(new MntTicketHistory
        {
            TicketId = ticket.Id,
            Action = HistoryAction.Commented,
            ChangedById = actor.Id,
            ChangedAt = createdAt,
            Note = "Admin 重新发起审批"
        });
        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(ticket.Id, ct);
    }

    private async Task EnsureApprovalAsync(MntTicket ticket, DateTime now, CancellationToken ct)
    {
        ticket.ApprovalRequired = true;
        var hasPending = await db.Approvals.AnyAsync(
            a => a.TicketId == ticket.Id && a.Decision == ApprovalDecision.Pending, ct);
        if (hasPending)
        {
            return;
        }

        var approver = await db.Users.FirstOrDefaultAsync(u => u.Role == UserRole.Admin, ct)
            ?? throw Validation("没有可用的 Admin 审批人");
        // 保证新审批记录的 CreatedAt 晚于历史记录，便于用最新审批判断关闭条件。
        var latestCreated = await db.Approvals
            .Where(a => a.TicketId == ticket.Id)
            .MaxAsync(a => (DateTime?)a.CreatedAt, ct);
        var createdAt = latestCreated is DateTime last && last >= now ? last.AddMilliseconds(1) : now;
        db.Approvals.Add(new MntApproval
        {
            TicketId = ticket.Id,
            ApproverId = approver.Id,
            Decision = ApprovalDecision.Pending,
            Comment = "High + Open 自动触发审批",
            CreatedAt = createdAt
        });
    }

    private async Task<MntUser> RequireUserAsync(Guid userId, CancellationToken ct) =>
        await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
        ?? throw NotFound($"用户 {userId} 不存在");

    private IQueryable<MntTicket> QueryDetail() =>
        db.Tickets.AsNoTracking()
            .Include(t => t.Requester)
            .Include(t => t.Assignee)
            .Include(t => t.History).ThenInclude(h => h.ChangedBy)
            .Include(t => t.Approvals).ThenInclude(a => a.Approver);

    private async Task<TicketDetailDto> LoadDetailAsync(Guid ticketId, CancellationToken ct)
    {
        var ticket = await QueryDetail().FirstOrDefaultAsync(t => t.Id == ticketId, ct)
            ?? throw NotFound($"工单 {ticketId} 不存在");
        return ToDetailDto(ticket);
    }

    /// <summary>
    /// 演示用角色范围（v2.1 部门/BU 近似）：Employee 只看自己创建的；Engineer 只看本部门（按工单 mnt_Department）未闭环工单；Admin 看全部。
    /// </summary>
    private static IQueryable<MntTicket> ApplyScope(IQueryable<MntTicket> query, MntUser actor) => actor.Role switch
    {
        UserRole.Admin => query,
        UserRole.Engineer => query.Where(t => t.Status != TicketStatus.Closed && t.Department == actor.Department),
        _ => query.Where(t => t.RequesterId == actor.Id)
    };

    private static bool CanView(MntUser actor, MntTicket ticket) => actor.Role switch
    {
        UserRole.Admin => true,
        UserRole.Engineer => ticket.Status != TicketStatus.Closed
            && string.Equals(ticket.Department, actor.Department, StringComparison.OrdinalIgnoreCase),
        _ => ticket.RequesterId == actor.Id
    };

    private static UserDto ToDto(MntUser user) =>
        new(user.Id, user.EmployeeNo, user.Name, user.Email, user.Role, user.Department);

    private static TicketDto ToDto(MntTicket ticket) => new(
        ticket.Id,
        ticket.TicketNumber,
        ticket.Title,
        ticket.Device,
        ticket.Department,
        ticket.Status,
        ticket.Priority,
        ToDto(ticket.Requester!),
        ticket.Assignee is null ? null : ToDto(ticket.Assignee),
        ticket.CreatedAt,
        ticket.ClosedAt,
        ticket.ApprovalRequired);

    private static TicketDetailDto ToDetailDto(MntTicket ticket) => new(
        ToDto(ticket),
        ticket.History
            .OrderBy(h => h.ChangedAt)
            .Select(h => new HistoryDto(
                h.Id,
                h.Action,
                h.ChangedBy is null ? null : ToDto(h.ChangedBy),
                h.ChangedAt,
                h.Note))
            .ToList(),
        ticket.Approvals
            .OrderBy(a => a.CreatedAt)
            .Select(a => new ApprovalDto(
                a.Id,
                a.TicketId,
                ToDto(a.Approver!),
                a.Decision,
                a.Comment,
                a.CreatedAt,
                a.DecidedAt))
            .ToList());

    private static TicketRuleException Validation(string message) => new(TicketRuleError.Validation, message);

    private static TicketRuleException Forbidden(string message) => new(TicketRuleError.Forbidden, message);

    private static TicketRuleException NotFound(string message) => new(TicketRuleError.NotFound, message);

    private static TicketRuleException Conflict(string message) => new(TicketRuleError.Conflict, message);
}
