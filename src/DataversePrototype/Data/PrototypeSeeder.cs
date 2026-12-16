using DataversePrototype.Security;

namespace DataversePrototype.Data;

/// <summary>
/// 原型种子：employee / engineer / admin 三个开发账号 + 8 条与 samples/powerplatform/tickets.csv 对齐的工单。
/// v2.1：employee 属于 Production，engineer/admin 属于 Facility，用于演示部门（BU）记录范围。
/// Week19：账号带 PBKDF2 密码哈希，EmployeeNo 即 JWT 登录名；开发口令见 <see cref="GetDevPassword"/> 与 README。
/// </summary>
public static class PrototypeSeeder
{
    /// <summary>开发验证账号口令（与 Maintenance.Api 的 Development 账号保持一致，仅本地演示使用）。</summary>
    public static string GetDevPassword(string employeeNo) => employeeNo switch
    {
        "employee" => "Employee#123",
        "engineer" => "Engineer#123",
        "admin" => "Admin#123",
        _ => throw new ArgumentOutOfRangeException(nameof(employeeNo), employeeNo, "未知的开发账号")
    };

    // 三个固定开发口令的哈希只算一次，避免每个测试库重复 PBKDF2 10 万次迭代拖慢测试。
    private static readonly Lazy<IReadOnlyDictionary<string, string>> DevPasswordHashes = new(() =>
    {
        var hasher = new Pbkdf2PasswordHasher();
        return new Dictionary<string, string>
        {
            ["employee"] = hasher.Hash(GetDevPassword("employee")),
            ["engineer"] = hasher.Hash(GetDevPassword("engineer")),
            ["admin"] = hasher.Hash(GetDevPassword("admin"))
        };
    });

    public static void Seed(DataverseDbContext db)
    {
        if (db.Users.Any())
        {
            return;
        }

        var hashes = DevPasswordHashes.Value;
        var admin = new MntUser
        {
            EmployeeNo = "admin",
            Name = "王敏",
            Email = "admin@contoso.local",
            Role = UserRole.Admin,
            Department = "Facility",
            PasswordHash = hashes["admin"]
        };
        var engineer = new MntUser
        {
            EmployeeNo = "engineer",
            Name = "李强",
            Email = "engineer@contoso.local",
            Role = UserRole.Engineer,
            Department = "Facility",
            PasswordHash = hashes["engineer"]
        };
        var employee = new MntUser
        {
            EmployeeNo = "employee",
            Name = "张伟",
            Email = "employee@contoso.local",
            Role = UserRole.Employee,
            Department = "Production",
            PasswordHash = hashes["employee"]
        };
        db.Users.AddRange(admin, engineer, employee);

        var tickets = new List<MntTicket>();
        var histories = new List<MntTicketHistory>();
        var approvals = new List<MntApproval>();

        void AddTicket(
            int number,
            string title,
            string device,
            TicketStatus status,
            TicketPriority priority,
            DateTime createdAt,
            DateTime? closedAt,
            MntUser requester,
            MntUser? assignee)
        {
            var isHighOpen = priority == TicketPriority.High && status == TicketStatus.Open;
            var ticket = new MntTicket
            {
                TicketNumber = number,
                Title = title,
                Device = device,
                Department = requester.Department,
                Status = status,
                Priority = priority,
                RequesterId = requester.Id,
                AssigneeId = assignee?.Id,
                CreatedAt = createdAt,
                ClosedAt = closedAt,
                ApprovalRequired = isHighOpen
            };
            tickets.Add(ticket);

            histories.Add(new MntTicketHistory
            {
                TicketId = ticket.Id,
                Action = HistoryAction.Created,
                ChangedById = requester.Id,
                ChangedAt = createdAt,
                Note = "创建工单"
            });

            if (assignee is not null)
            {
                histories.Add(new MntTicketHistory
                {
                    TicketId = ticket.Id,
                    Action = HistoryAction.Assigned,
                    ChangedById = admin.Id,
                    ChangedAt = createdAt.AddMinutes(10),
                    Note = $"分配给 {assignee.Name}"
                });
            }

            if (status == TicketStatus.InProgress)
            {
                histories.Add(new MntTicketHistory
                {
                    TicketId = ticket.Id,
                    Action = HistoryAction.StatusChanged,
                    ChangedById = engineer.Id,
                    ChangedAt = createdAt.AddMinutes(30),
                    Note = "状态 Open → InProgress"
                });
            }

            if (closedAt is not null)
            {
                histories.Add(new MntTicketHistory
                {
                    TicketId = ticket.Id,
                    Action = HistoryAction.Closed,
                    ChangedById = admin.Id,
                    ChangedAt = closedAt.Value,
                    Note = "关闭工单"
                });
            }

            if (isHighOpen)
            {
                approvals.Add(new MntApproval
                {
                    TicketId = ticket.Id,
                    ApproverId = admin.Id,
                    Decision = ApprovalDecision.Pending,
                    Comment = "High + Open 自动触发审批",
                    CreatedAt = createdAt
                });
            }
        }

        // 数据与 samples/powerplatform/tickets.csv 一致；报修人有意分散到三个账号，便于演示角色范围。
        AddTicket(1, "空压机异响", "EQ-001", TicketStatus.Open, TicketPriority.High,
            Utc(2026, 12, 12, 22, 55, 15), null, employee, null);
        AddTicket(2, "传送带跑偏", "EQ-007", TicketStatus.InProgress, TicketPriority.Medium,
            Utc(2026, 12, 13, 1, 55, 15), null, engineer, engineer);
        AddTicket(3, "叉车电池告警", "EQ-012", TicketStatus.Closed, TicketPriority.High,
            Utc(2026, 12, 12, 1, 55, 15), Utc(2026, 12, 13, 9, 20, 0), employee, engineer);
        AddTicket(4, "打印机卡纸", "PRN-02", TicketStatus.Closed, TicketPriority.Low,
            Utc(2026, 12, 13, 2, 10, 0), Utc(2026, 12, 13, 3, 0, 0), admin, engineer);
        AddTicket(5, "冷却塔水泵渗漏", "EQ-021", TicketStatus.Open, TicketPriority.High,
            Utc(2026, 12, 13, 5, 30, 0), null, employee, null);
        AddTicket(6, "包装线光电传感器失灵", "EQ-033", TicketStatus.InProgress, TicketPriority.Medium,
            Utc(2026, 12, 13, 6, 15, 0), null, engineer, engineer);
        AddTicket(7, "配电柜温度偏高", "EQ-040", TicketStatus.Open, TicketPriority.High,
            Utc(2026, 12, 13, 8, 45, 0), null, employee, null);
        AddTicket(8, "叉车轮胎磨损", "EQ-012", TicketStatus.Closed, TicketPriority.Low,
            Utc(2026, 12, 13, 10, 5, 0), Utc(2026, 12, 13, 11, 30, 0), admin, engineer);

        db.Tickets.AddRange(tickets);
        db.Histories.AddRange(histories);
        db.Approvals.AddRange(approvals);
        db.SaveChanges();
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute, int second) =>
        new(year, month, day, hour, minute, second, DateTimeKind.Utc);
}
