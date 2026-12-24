namespace OpsDesk.Api.Data;

/// <summary>对应 Dataverse v2 模型中的 mnt_Role Choice（内部值英文）。</summary>
public enum UserRole
{
    Employee,
    Engineer,
    Admin
}

/// <summary>对应 mnt_Status Choice：Open 待处理 / InProgress 处理中 / Closed 已关闭。</summary>
public enum TicketStatus
{
    Open,
    InProgress,
    Closed
}

/// <summary>对应 mnt_Priority Choice：High 高 / Medium 中 / Low 低。</summary>
public enum TicketPriority
{
    High,
    Medium,
    Low
}

/// <summary>
/// 对应 mnt_Decision Choice：Pending 待审批 / Approved 通过 / Rejected 驳回；
/// Cancelled 为 v2.1 原型扩展（High 降级时取消待审批）。
/// </summary>
public enum ApprovalDecision
{
    Pending,
    Approved,
    Rejected,
    Cancelled
}

/// <summary>对应 mnt_Action Choice：创建 / 指派 / 状态变更 / 备注 / 关闭。</summary>
public enum HistoryAction
{
    Created,
    Assigned,
    StatusChanged,
    Commented,
    Closed
}

public sealed class MntUser
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string EmployeeNo { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public UserRole Role { get; set; }

    public string Department { get; set; } = string.Empty;

    /// <summary>PBKDF2 密码哈希（Week19 JWT 登录）：EmployeeNo 作为登录名，不新增 Username 列。</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public List<MntTicket> RequestedTickets { get; set; } = [];

    public List<MntTicket> AssignedTickets { get; set; } = [];

    public List<MntTicketHistory> Histories { get; set; } = [];

    public List<MntApproval> Approvals { get; set; } = [];
}

public sealed class MntTicket
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>业务编号，对应样例 CSV 的 ticketId（基础演示档 1–8；丰富演示档追加 9–24）。</summary>
    public int TicketNumber { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Device { get; set; } = string.Empty;

    /// <summary>v2.1：工单归属部门（Business Unit 近似），创建时取报修人部门，避免换报修人后范围漂移。</summary>
    public string Department { get; set; } = string.Empty;

    public TicketStatus Status { get; set; } = TicketStatus.Open;

    public TicketPriority Priority { get; set; } = TicketPriority.Medium;

    public Guid RequesterId { get; set; }

    public MntUser? Requester { get; set; }

    public Guid? AssigneeId { get; set; }

    public MntUser? Assignee { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public bool ApprovalRequired { get; set; }

    /// <summary>乐观并发版本号：每次工单变更递增，EF 以其原始值作为 UPDATE 条件（mnt_Version）。</summary>
    public int Version { get; set; } = 1;

    public List<MntTicketHistory> History { get; set; } = [];

    public List<MntApproval> Approvals { get; set; } = [];
}

public sealed class MntTicketHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TicketId { get; set; }

    public MntTicket? Ticket { get; set; }

    public HistoryAction Action { get; set; }

    public Guid? ChangedById { get; set; }

    public MntUser? ChangedBy { get; set; }

    public DateTime ChangedAt { get; set; }

    public string Note { get; set; } = string.Empty;
}

public sealed class MntApproval
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TicketId { get; set; }

    public MntTicket? Ticket { get; set; }

    public Guid ApproverId { get; set; }

    public MntUser? Approver { get; set; }

    public ApprovalDecision Decision { get; set; } = ApprovalDecision.Pending;

    public string Comment { get; set; } = string.Empty;

    public DateTime? DecidedAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
