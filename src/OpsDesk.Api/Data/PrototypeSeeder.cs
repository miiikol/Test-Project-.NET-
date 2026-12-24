using OpsDesk.Api.Security;

namespace OpsDesk.Api.Data;

/// <summary>
/// 原型种子（Week24 起分两档，均由 Seed:DemoUsers 控制是否写入）：
/// - 基础演示档（默认）：8 个多角色/多部门演示账号 + 8 条与 samples/powerplatform/tickets.csv 对齐的工单（#1–#8）；
///   该档位同时是 PAD 对账、E2E、演示视频与截图的稳定基线，不随丰富演示档改变。
/// - 丰富演示档（Seed:DemoProfile=rich）：在基础档之上追加 #9–#24 共 16 条跨部门工单（Facility / Production / Logistics），
///   覆盖 Open / InProgress / Closed 与 Pending / Approved / Rejected 审批，便于演示多管理员、多工程师、多员工的角色范围。
/// 账号带 PBKDF2 密码哈希，EmployeeNo 即 JWT 登录名；开发口令见 <see cref="GetDevPassword"/> 与 README。
/// </summary>
public static class PrototypeSeeder
{
    public const int BaseTicketCount = 8;

    public const int RichTicketCount = 24;

    public const string BaseProfile = "base";

    public const string RichProfile = "rich";

    private sealed record DemoUserSeed(
        string EmployeeNo,
        string Name,
        string Email,
        UserRole Role,
        string Department);

    private static readonly DemoUserSeed[] DemoUserSeeds =
    [
        new("admin", "王敏", "admin@contoso.local", UserRole.Admin, "Facility"),
        new("admin2", "赵磊", "admin2@contoso.local", UserRole.Admin, "Production"),
        new("engineer", "李强", "engineer@contoso.local", UserRole.Engineer, "Facility"),
        new("engineer2", "陈静", "engineer2@contoso.local", UserRole.Engineer, "Production"),
        new("engineer3", "刘洋", "engineer3@contoso.local", UserRole.Engineer, "Logistics"),
        new("employee", "张伟", "employee@contoso.local", UserRole.Employee, "Production"),
        new("employee2", "孙丽", "employee2@contoso.local", UserRole.Employee, "Logistics"),
        new("employee3", "周杰", "employee3@contoso.local", UserRole.Employee, "Facility")
    ];

    /// <summary>开发验证账号口令（仅本地演示使用；基础档与丰富演示档共用同一组账号）。</summary>
    public static string GetDevPassword(string employeeNo) => employeeNo switch
    {
        "employee" => "Employee#123",
        "employee2" => "Employee2#123",
        "employee3" => "Employee3#123",
        "engineer" => "Engineer#123",
        "engineer2" => "Engineer2#123",
        "engineer3" => "Engineer3#123",
        "admin" => "Admin#123",
        "admin2" => "Admin2#123",
        _ => throw new ArgumentOutOfRangeException(nameof(employeeNo), employeeNo, "未知的开发账号")
    };

    // 固定开发口令的哈希只算一次，避免每个测试库重复 PBKDF2 10 万次迭代拖慢测试。
    private static readonly Lazy<IReadOnlyDictionary<string, string>> DevPasswordHashes = new(() =>
    {
        var hasher = new Pbkdf2PasswordHasher();
        return DemoUserSeeds.ToDictionary(u => u.EmployeeNo, u => hasher.Hash(GetDevPassword(u.EmployeeNo)));
    });

    /// <summary>基础演示档：补齐演示账号并写入 #1–#8 基线工单（幂等：已有工单时不重复写入）。</summary>
    public static void Seed(DataverseDbContext db)
    {
        var users = EnsureDemoUsers(db);
        if (db.Tickets.Any())
        {
            return;
        }

        var admin = users["admin"];
        var engineer = users["engineer"];
        var employee = users["employee"];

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

    /// <summary>
    /// 丰富演示档：在基础档之上追加 #9–#24（Facility / Production / Logistics 跨部门工单），
    /// 覆盖多管理员、多工程师、多员工的角色范围与 Pending / Approved / Rejected 审批场景（幂等）。
    /// </summary>
    public static void SeedRichDemo(DataverseDbContext db)
    {
        var users = EnsureDemoUsers(db);
        if (db.Tickets.Any(t => t.TicketNumber > BaseTicketCount))
        {
            return;
        }

        var admin = users["admin"];
        var admin2 = users["admin2"];
        var engineer = users["engineer"];
        var engineer2 = users["engineer2"];
        var engineer3 = users["engineer3"];
        var employee = users["employee"];
        var employee2 = users["employee2"];
        var employee3 = users["employee3"];

        var tickets = new List<MntTicket>();
        var histories = new List<MntTicketHistory>();
        var approvals = new List<MntApproval>();

        void AddRichTicket(
            int number,
            string title,
            string device,
            TicketStatus status,
            TicketPriority priority,
            DateTime createdAt,
            DateTime? closedAt,
            MntUser requester,
            MntUser? assignee,
            MntUser? approver = null,
            ApprovalDecision? decision = null,
            string? comment = null,
            MntUser? closedBy = null)
        {
            var requiresApproval = priority == TicketPriority.High;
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
                ApprovalRequired = requiresApproval
            };
            tickets.Add(ticket);

            var departmentAdmin = requester.Department == "Facility" ? admin : admin2;

            histories.Add(new MntTicketHistory
            {
                TicketId = ticket.Id,
                Action = HistoryAction.Created,
                ChangedById = requester.Id,
                ChangedAt = createdAt,
                Note = "创建工单"
            });

            if (requiresApproval)
            {
                histories.Add(new MntTicketHistory
                {
                    TicketId = ticket.Id,
                    Action = HistoryAction.Commented,
                    ChangedById = requester.Id,
                    ChangedAt = createdAt.AddMinutes(1),
                    Note = "BR-03：High + Open 已触发审批"
                });
            }

            if (assignee is not null)
            {
                histories.Add(new MntTicketHistory
                {
                    TicketId = ticket.Id,
                    Action = HistoryAction.Assigned,
                    ChangedById = departmentAdmin.Id,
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
                    ChangedById = assignee?.Id ?? requester.Id,
                    ChangedAt = createdAt.AddMinutes(30),
                    Note = "状态 Open → InProgress"
                });
            }

            if (requiresApproval && decision is not null)
            {
                var approverUser = approver ?? departmentAdmin;
                var decidedAt = decision.Value is ApprovalDecision.Pending or ApprovalDecision.Cancelled
                    ? (DateTime?)null
                    : closedAt is not null ? closedAt.Value.AddMinutes(-90) : createdAt.AddHours(1);
                approvals.Add(new MntApproval
                {
                    TicketId = ticket.Id,
                    ApproverId = approverUser.Id,
                    Decision = decision.Value,
                    Comment = comment ?? "High + Open 自动触发审批",
                    CreatedAt = createdAt,
                    DecidedAt = decidedAt
                });

                if (decidedAt is not null && decision.Value is ApprovalDecision.Approved or ApprovalDecision.Rejected)
                {
                    var decisionText = decision.Value == ApprovalDecision.Approved ? "审批通过" : "审批驳回";
                    histories.Add(new MntTicketHistory
                    {
                        TicketId = ticket.Id,
                        Action = HistoryAction.Commented,
                        ChangedById = approverUser.Id,
                        ChangedAt = decidedAt.Value,
                        Note = string.IsNullOrWhiteSpace(comment) ? decisionText : $"{decisionText}：{comment}"
                    });
                }
            }

            if (closedAt is not null)
            {
                histories.Add(new MntTicketHistory
                {
                    TicketId = ticket.Id,
                    Action = HistoryAction.Closed,
                    ChangedById = (closedBy ?? departmentAdmin).Id,
                    ChangedAt = closedAt.Value,
                    Note = "关闭工单"
                });
            }
        }

        // ---- Facility（报修人 employee3 周杰，工程师 engineer 李强，管理员 admin 王敏）----
        AddRichTicket(9, "中央空调滤网堵塞", "HV-045", TicketStatus.Open, TicketPriority.High,
            Utc(2026, 12, 14, 8, 10, 0), null, employee3, null,
            admin, ApprovalDecision.Pending, "High + Open 自动触发审批");
        AddRichTicket(10, "照明配电箱跳闸", "EL-048", TicketStatus.InProgress, TicketPriority.High,
            Utc(2026, 12, 14, 10, 20, 0), null, employee3, engineer,
            admin, ApprovalDecision.Approved, "已确认现场安全措施，同意关闭");
        AddRichTicket(11, "消防门闭门器松动", "FD-011", TicketStatus.Open, TicketPriority.Medium,
            Utc(2026, 12, 15, 8, 40, 0), null, employee3, null);
        AddRichTicket(12, "会议室投影仪无信号", "AV-006", TicketStatus.Closed, TicketPriority.Low,
            Utc(2026, 12, 14, 14, 0, 0), Utc(2026, 12, 14, 16, 20, 0), employee3, engineer,
            closedBy: admin);
        AddRichTicket(13, "洗手间水管漏水", "PL-002", TicketStatus.Closed, TicketPriority.High,
            Utc(2026, 12, 13, 9, 5, 0), Utc(2026, 12, 14, 11, 40, 0), employee3, engineer,
            admin, ApprovalDecision.Approved, "维修完成并复核，同意关闭", admin2);

        // ---- Production（报修人 employee 张伟，工程师 engineer2 陈静，管理员 admin2 赵磊）----
        AddRichTicket(14, "冲压机液压油温高", "EQ-052", TicketStatus.InProgress, TicketPriority.High,
            Utc(2026, 12, 15, 7, 35, 0), null, employee, engineer2,
            admin2, ApprovalDecision.Pending, "High + Open 自动触发审批");
        AddRichTicket(15, "装配线气动扳手漏气", "EQ-055", TicketStatus.Open, TicketPriority.Medium,
            Utc(2026, 12, 15, 9, 10, 0), null, employee, null);
        AddRichTicket(16, "输送带电机温度异常", "EQ-058", TicketStatus.Open, TicketPriority.High,
            Utc(2026, 12, 16, 8, 5, 0), null, employee, null,
            admin2, ApprovalDecision.Pending, "High + Open 自动触发审批");
        AddRichTicket(17, "注塑机加热圈不升温", "EQ-061", TicketStatus.InProgress, TicketPriority.Medium,
            Utc(2026, 12, 15, 11, 30, 0), null, employee, engineer2);
        AddRichTicket(18, "包装机封口不良", "EQ-063", TicketStatus.Closed, TicketPriority.High,
            Utc(2026, 12, 14, 7, 50, 0), Utc(2026, 12, 15, 10, 10, 0), employee, engineer2,
            admin2, ApprovalDecision.Approved, "更换热封元件后试机正常", admin2);
        AddRichTicket(19, "空压机储气罐排水阀故障", "EQ-066", TicketStatus.Closed, TicketPriority.Low,
            Utc(2026, 12, 16, 9, 40, 0), Utc(2026, 12, 16, 12, 5, 0), employee, engineer2,
            closedBy: admin2);

        // ---- Logistics（报修人 employee2 孙丽，工程师 engineer3 刘洋，管理员 admin2 赵磊）----
        AddRichTicket(20, "叉车电池鼓包", "EQ-070", TicketStatus.Open, TicketPriority.High,
            Utc(2026, 12, 15, 13, 15, 0), null, employee2, null,
            admin2, ApprovalDecision.Rejected, "需补充电池安全评估后再提交");
        AddRichTicket(21, "仓库照明灯闪烁", "WH-003", TicketStatus.InProgress, TicketPriority.Medium,
            Utc(2026, 12, 16, 8, 50, 0), null, employee2, engineer3);
        AddRichTicket(22, "货架防撞护栏变形", "WH-007", TicketStatus.Open, TicketPriority.Medium,
            Utc(2026, 12, 16, 10, 5, 0), null, employee2, null);
        AddRichTicket(23, "电动托盘车制动失灵", "EQ-073", TicketStatus.Closed, TicketPriority.High,
            Utc(2026, 12, 13, 15, 30, 0), Utc(2026, 12, 14, 11, 15, 0), employee2, engineer3,
            admin, ApprovalDecision.Approved, "更换制动片并路试合格", admin);
        AddRichTicket(24, "地磅传感器漂移", "WH-010", TicketStatus.Open, TicketPriority.Low,
            Utc(2026, 12, 16, 11, 20, 0), null, employee2, null);

        db.Tickets.AddRange(tickets);
        db.Histories.AddRange(histories);
        db.Approvals.AddRange(approvals);
        db.SaveChanges();
    }

    private static Dictionary<string, MntUser> EnsureDemoUsers(DataverseDbContext db)
    {
        var users = db.Users.ToList().ToDictionary(u => u.EmployeeNo, StringComparer.OrdinalIgnoreCase);
        var hashes = DevPasswordHashes.Value;
        var added = false;
        foreach (var seed in DemoUserSeeds)
        {
            if (users.ContainsKey(seed.EmployeeNo))
            {
                continue;
            }

            var user = new MntUser
            {
                EmployeeNo = seed.EmployeeNo,
                Name = seed.Name,
                Email = seed.Email,
                Role = seed.Role,
                Department = seed.Department,
                PasswordHash = hashes[seed.EmployeeNo]
            };
            db.Users.Add(user);
            users[seed.EmployeeNo] = user;
            added = true;
        }

        if (added)
        {
            db.SaveChanges();
        }

        return users;
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute, int second) =>
        new(year, month, day, hour, minute, second, DateTimeKind.Utc);
}
