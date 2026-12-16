# Power Platform：Dataverse 四表模型 v2 + PAD 桌面流（读 CSV → 生成日报）

> 边界：2026-12-15 无 M365/Entra 租户，无法创建标准试用环境或 Dataverse（见 [powerplatform-fundamentals.md](powerplatform-fundamentals.md)）。
> 本文的 Dataverse 模型是**设计稿 v2（待租户落地）**；PAD 部分为**本机真实跑通**（脚本版与原生动作版均已运行成功）。
> 不伪造云端环境或未执行的运行结果。

## 1. Dataverse 四表模型 v2（设计稿，待租户落地）

> 命名规范：表与自定义列统一 `mnt_` 前缀；主键用 Dataverse 自动生成的 GUID，业务显示用 `mnt_TicketNumber`；
> Choice 的内部值用英文，显示标签用中文。模型映射自 Maintenance.Api 的工单域，原计划差旅 4 表改为维修工单域以与项目一致。

### 1.1 四张表

| 表（逻辑名） | 用途 | 关键列 |
| --- | --- | --- |
| `mnt_Ticket` | 工单主表 | `mnt_TicketNumber`（自动编号/文本）、`mnt_Title`、`mnt_Device`、`mnt_Department`（v2.1：工单归属部门，创建时取报修人部门）、`mnt_Status`（Choice: Open/InProgress/Closed）、`mnt_Priority`（Choice: High/Medium/Low）、`mnt_Requester`（Lookup→mnt_User）、`mnt_Assignee`（Lookup→mnt_User）、`mnt_CreatedAt`、`mnt_ClosedAt`、`mnt_ApprovalRequired`（Yes/No）、`mnt_Version`（v2.2 原型乐观并发版本号；云端对应行版本/ETag 或并发插件） |
| `mnt_TicketHistory` | 工单变更历史 | `mnt_Ticket`（Lookup→mnt_Ticket）、`mnt_Action`（Choice: Created/Assigned/StatusChanged/Commented/Closed）、`mnt_ChangedBy`（Lookup→mnt_User）、`mnt_ChangedAt`、`mnt_Note` |
| `mnt_User` | 员工/工程师/管理员 | `mnt_EmployeeNo`（文本/自动编号）、`mnt_Name`、`mnt_Email`、`mnt_Role`（Choice: Employee/Engineer/Admin）、`mnt_Department`（Choice 或文本） |
| `mnt_Approval` | 审批记录 | `mnt_Ticket`（Lookup→mnt_Ticket）、`mnt_Approver`（Lookup→mnt_User）、`mnt_Decision`（Choice: Pending/Approved/Rejected）、`mnt_Comment`、`mnt_DecidedAt` |

> `mnt_User` 是教学用自定义表，便于练建模；真实项目可映射到系统 `systemuser`，见 1.8 自问。

### 1.2 Choice 取值

| 列 | 内部值（英文） | 显示标签（中文） |
| --- | --- | --- |
| `mnt_Status` | `Open` / `InProgress` / `Closed` | 待处理 / 处理中 / 已关闭 |
| `mnt_Priority` | `High` / `Medium` / `Low` | 高 / 中 / 低 |
| `mnt_Action` | `Created` / `Assigned` / `StatusChanged` / `Commented` / `Closed` | 创建 / 指派 / 状态变更 / 备注 / 关闭 |
| `mnt_Role` | `Employee` / `Engineer` / `Admin` | 员工 / 工程师 / 管理员 |
| `mnt_Decision` | `Pending` / `Approved` / `Rejected`（v2.1 原型扩展 `Cancelled`） | 待审批 / 通过 / 驳回（v2.1：High 降级取消待审批） |

### 1.3 关系与级联

```mermaid
erDiagram
  mnt_User ||--o{ mnt_Ticket : "Requester (必填)"
  mnt_User ||--o{ mnt_Ticket : "Assignee (可选)"
  mnt_Ticket ||--o{ mnt_TicketHistory : "含"
  mnt_User ||--o{ mnt_TicketHistory : "ChangedBy"
  mnt_Ticket ||--o{ mnt_Approval : "含"
  mnt_User ||--o{ mnt_Approval : "Approver"
```

| 关系 | 类型 | 必填 | 删除父记录行为 | 说明 |
| --- | --- | --- | --- | --- |
| `mnt_User` → `mnt_Ticket`（Requester） | 1:N | 是 | Restrict（限制） | 还有工单的用户不能删 |
| `mnt_User` → `mnt_Ticket`（Assignee） | 1:N | 否 | Remove Link（清空引用） | 负责人离职/删除时工单保留 |
| `mnt_Ticket` → `mnt_TicketHistory` | 1:N | 是 | Restrict（限制） | 保护审计轨迹，不随工单删 |
| `mnt_User` → `mnt_TicketHistory`（ChangedBy） | 1:N | 否 | Remove Link | 历史保留 |
| `mnt_Ticket` → `mnt_Approval` | 1:N | 是 | Restrict | 审批记录保留 |
| `mnt_User` → `mnt_Approval`（Approver） | 1:N | 是 | Restrict | 审批人不可误删 |

> 同一张 `mnt_Ticket` 上有两个指向 `mnt_User` 的 Lookup，关系/导航名要区分（如 `mnt_Requester` 与 `mnt_Assignee`），
> 表单与视图里用不同显示名，避免混淆。

### 1.4 业务规则（≥3 条，写清条件 → 动作）

| 编号 | 条件 | 动作 / 效果 |
| --- | --- | --- |
| **BR-01** | `mnt_Status = Closed` | `mnt_ClosedAt` 必填；关闭后禁止修改 `mnt_Title` / `mnt_Device` / `mnt_Priority` / `mnt_Assignee`（锁定或提示） |
| **BR-02** | `mnt_Status = InProgress` | `mnt_Assignee` 必填 |
| **BR-03** | `mnt_Priority = High` 且 `mnt_Status = Open` | `mnt_ApprovalRequired = Yes`，或提示创建审批记录 |
| **BR-04**（可选） | `mnt_Status` 从 `Closed` 改回其他 | 清空 `mnt_ClosedAt`，仅允许管理员重开 |

**业务规则 vs 计算列 vs 插件/流的取舍：**

- 简单校验、必填、字段锁定 → **Business Rule**；
- 只读派生值 → **Calculated Column**（例：`mnt_DisplayName = mnt_TicketNumber + " - " + mnt_Title`）；
- 不要尝试把 `NOW()` 之类时间逻辑硬塞进计算列，超时判断交给流或视图；
- 跨表、复杂事务、外部调用 → 插件或 Power Automate。

### 1.5 安全角色矩阵

| 表 / 操作 | Employee | Engineer | Admin |
| --- | --- | --- | --- |
| `mnt_Ticket` | 创建；读自己的；改自己未关闭的描述 | 读写指派给自己的 / 全部 Open+InProgress；改状态、负责人 | 全部；关闭 / 重开；删除受限 |
| `mnt_TicketHistory` | 读自己工单的历史 | 创建 / 读 | 全部 |
| `mnt_User` | 读自己 | 读（业务需要） | 读写（有限） |
| `mnt_Approval` | 读自己工单的审批 | 读 / 发起 | 审批 / 全部 |

**记录范围（Record-level scope）设计：**

- Employee 用 **User** 范围（只看自己创建的）；Engineer 用 **Business Unit** 范围（看本部门）；
  Admin 才用 **Organization**；
- 不给所有角色 Organization：会造成跨部门数据泄露；
- **Delete 默认不给**普通角色（Employee/Engineer 只能改状态或描述，不能删工单）。

### 1.6 审计与命名

- **表/列前缀**：统一 `mnt_`；**主键**由 Dataverse 生成 GUID，业务编号用 `mnt_TicketNumber`；
- **Choice**：内部值英文，显示标签中文；schema name 不允许中文或空格；
- **开启审计**：`mnt_Ticket` 的 `mnt_Status` / `mnt_Priority` / `mnt_Assignee` / `mnt_ClosedAt`；
  `mnt_Approval` 的 `mnt_Decision` / `mnt_Approver`；
- **审计保留**：默认按环境/合规要求保留一段时间（如 90 天）；管理员可查 Audit History，普通用户不可见。

### 1.7 与现有 SQLite 实体的映射

| SQLite（Maintenance.Api） | Dataverse v2 | 备注 |
| --- | --- | --- |
| `Tickets.Id` | `mnt_Ticket.mnt_TicketNumber` | 迁移时保留原编号便于对照 |
| `Tickets.Title` | `mnt_Ticket.mnt_Title` | 直接映射 |
| `Tickets.Device` | `mnt_Ticket.mnt_Device` | 当前为文本；后续可拆 `mnt_Asset` 查找 |
| `Tickets.Status` | `mnt_Ticket.mnt_Status` | 字符串 → Choice |
| `Tickets.CreatedAt` | `mnt_Ticket.mnt_CreatedAt` | 注意时区换算 |
| `StatusHistory` | `mnt_TicketHistory` | 逐条迁移 |
| `Tickets.ClosedAt/ClosedBy` | `mnt_Ticket.mnt_ClosedAt` / `mnt_ClosedBy`（可映射 `mnt_Assignee` 或扩展） | 关闭信息 |
| `Users` | `mnt_User` | 真实项目映射到 `systemuser` |

### 1.8 设计评审自问

1. **为什么用自定义 `mnt_User` 而不是直接 `systemuser`？** 教学先练建模；真实项目应复用 `systemuser`，
   迁移时把 `mnt_User.mnt_Email` 映射到 `systemuser.domainname`，`mnt_Role` 改由安全角色承载。
2. **两个 `mnt_User → mnt_Ticket` 的 Lookup 怎么区分？** 关系/导航名分 `Requester` 与 `Assignee`，
   表单里显示为「报修人」「负责人」。
3. **Closed 后不准编辑靠业务规则还是安全角色？** 字段锁定用业务规则（BR-01）；权限边界用安全角色；两者配合。
4. **托管解决方案里业务规则改错怎么回滚？** 通过解决方案层（Solution Layer）删除上层托管层并发布上一版本，
   或在开发环境修正后重新导出托管 solution 升级。

### 1.9 v2.1 / v2.2 / v2.3 原型补充规则（本地原型已验证）

> 以下规则在本地原型 `src/DataversePrototype` 落地并经 73 个测试验证，细则见 [dataverse-prototype.md](dataverse-prototype.md)。

1. **部门 / BU 记录范围一致**：`mnt_Ticket` 增加 `mnt_Department`（创建时取报修人部门，避免换报修人后范围漂移）。`Employee` 只看自己创建的工单；`Engineer` 只看**本部门**（按工单 `mnt_Department`）且状态为 `Open` / `InProgress` 的工单；`Admin` 看全部。
   列表、详情、历史、审批查询与更新/分配/状态流转等写操作使用同一范围判定（越权返回 403）。
2. **字段级权限**：`Employee` 只能修改自己**未关闭**工单的 `mnt_Title` / `mnt_Device`；修改 `mnt_Priority` → 403；已关闭工单修改仍按 BR-01 返回 409。
3. **审批 ↔ 关闭联动**：`ApprovalRequired = true`（High + Open）的工单，最新审批为 `Pending` / `Rejected` 时禁止关闭（409）；只有 `Approved` 才能关闭。`Admin` 可对最新为 `Rejected` 的审批**重新发起审批**（生成新的 `Pending` 记录并写历史）。
4. **High 降级取消审批**：`Admin` 把 `High` 降为 `Medium` / `Low` 时，清空 `ApprovalRequired`、把 `Pending` 审批置为 `Cancelled`（写 `DecidedAt`）并写入历史；之后该工单按普通工单直接关闭。
5. **Choice 扩展**：`mnt_Decision` 增加 `Cancelled`（仅由降级取消产生，审批接口不接受手工传入）。
6. **重开 High 重新审批（v2.2）**：仅 `Admin` 可重开已关闭工单；重开 High 时清 `ClosedAt`、置 `ApprovalRequired = true`、新建 `Pending` 审批并写历史（旧审批保留作审计，最新为 Pending 所以再次关闭被 409 拦截，审批通过后才可关闭）；重开 Medium / Low 置 `ApprovalRequired = false`，可直接关闭。
7. **关闭校验 409 细分（v2.2）**：`ApprovalRequired = true` 关闭失败时按原因返回子错误码 `approval_pending` / `approval_rejected` / `approval_missing`（ProblemDetails `extensions.code`）。
8. **乐观并发（v2.2）**：`mnt_Ticket.mnt_Version` 作为并发令牌，写操作成功后递增；同版本两个请求更新时一个成功、另一个 409 `concurrency_conflict`，不静默覆盖。
9. **编号并发与迁移（v2.2）**：`TicketNumber = Max+1` 并发冲突或 SQLite 写锁忙时清理跟踪后重试，耗尽返回 409 `ticket_number_conflict`（云端应改用自动编号列）；建库改用 EF Core 迁移（`Database.Migrate()`，迁移文件入库），不再使用 `EnsureCreated`。
10. **工作台、一键演示与用户列表范围（v2.3）**：新增原生静态审批工作台 `/demo.html`（身份切换、High + 未闭环 `#1/#5/#7`、审批/驳回/关闭/重开/重发、显示 409 子错误码）与一键脚本 `scripts/run-local-demo.ps1`；`GET /api/users` 按身份收窄（Employee 自己 / Engineer 本部门 / Admin 全部）。
11. **OpsDesk 真实登录（v2.4 / Week19）**：`mnt_User` 增加 `mnt_PasswordHash`（PBKDF2，应用侧认证字段，非 Dataverse 模型列），`EmployeeNo` 兼登录名；`POST /api/auth/login` 发 JWT，所有 `/api/*` 需 Bearer，`X-Demo-User` 演示头移除；工作台加登录框（`sessionStorage` + Bearer）。

## 2. PAD 桌面流：读 CSV → 生成日报

### 2.1 目标与输入输出

- 输入：`samples/powerplatform/tickets.csv`（UTF-8），报告日期 `ReportDate`。
- 处理：按报告日期筛选当天创建的工单，统计状态分布、优先级分布、当日关闭数、未闭环数。
- 输出：`daily-report-<ReportDate>.md`（Markdown 日报）。

### 2.2 变量

| 变量 | 类型 | 说明 |
| --- | --- | --- |
| `CsvPath` | 文本 | CSV 绝对路径 |
| `ReportDate` | 文本 `yyyy-MM-dd` | 报告日期 |
| `Rows` | 数据表 | `Read from CSV file` 的输出 |
| `NewCount` / `OpenCount` / `InProgressCount` / `ClosedNewCount` | 数字 | 当日新建与状态分布 |
| `ClosedDateCount` | 数字 | 当日关闭数 |
| `UnclosedCount` | 数字 | 未闭环累计（Open + InProgress） |
| `ReportPath` | 文本 | 输出文件路径 |

### 2.3 预期输出（基于样例 CSV，`ReportDate=2026-12-13`）

每次运行应得到 **6 / 2 / 2 / 2 / 3 / 5**（新建 6、待处理 2、处理中 2、已关闭 2、当日关闭 3、未闭环累计 5）与 6 行明细：

```markdown
# 设备维修日报 2026-12-13

- 当日新建工单：6
- 状态分布：待处理 2 / 处理中 2 / 已关闭 2
- 当日关闭：3
- 未闭环（Open + InProgress）累计：5

## 当日新建明细
| # | 标题 | 设备 | 状态 | 优先级 |
| --- | --- | --- | --- | --- |
| 2 | 传送带跑偏 | EQ-007 | 处理中 | 中 |
| 4 | 打印机卡纸 | PRN-02 | 已关闭 | 低 |
| 5 | 冷却塔水泵渗漏 | EQ-021 | 待处理 | 高 |
| 6 | 包装线光电传感器失灵 | EQ-033 | 处理中 | 中 |
| 7 | 配电柜温度偏高 | EQ-040 | 待处理 | 高 |
| 8 | 叉车轮胎磨损 | EQ-012 | 已关闭 | 低 |
```

## 3. 本机执行状态

### 3.1 脚本版（已跑通，保留）

- 流：`无标题`（建议重命名 `TicketDailyReport_PowerShell`；PAD 动作：运行 PowerShell 脚本）。
- 脚本：`samples/powerplatform/generate-daily-report.ps1`。
- 运行输出（2026-12-15 复跑）：

  ```text
  Report written: D:\work\dotnet-m365-learning\daily-report-2026-12-13.md
  NewToday=6 Open=2 InProgress=2 Closed=2 ClosedOnDate=3 Unclosed=5
  ```

- 截图：`docs/images/pad-flow-working.png`。
- 结论：PAD 做编排 + PowerShell 做 CSV 计算，1 个动作，适合交付/维护。

### 3.2 原生动作版（已完成并跑通）

> 2026-12-15：直接在本机 `TicketDailyReport` 上修复完成，**已清除断点、保存并运行成功**；输出与 2.4 节一致：6/2/2/2/3/5 + 6 行明细（中文状态与优先级）。截图：`docs/images/pad-flow-native.png`。

最终结构（详见 `PAD_DAILY_REPORT_GUIDE.md` 第 10 节）：

1. 从 CSV 文件读取 → `CsvTable`；
2. 设置 `ReportDate = 2026-12-13`；
3. 6 个「筛选数据表」：`NewToday`、`NewOpen`、`NewInProgress`、`NewClosed`、`ClosedOnDate`、`Unclosed`；
4. 6 个「设置变量」计数（全部放在筛选之后）；
5. 「将文本写入文件」覆盖写汇总 + 表头；
6. 「对于每个」`%NewToday%`，当前项 `CurrentTicket`：
   - Switch `%CurrentTicket['status']%`：Case `Open`→待处理，Case `InProgress`→处理中，Default→已关闭；
   - Switch `%CurrentTicket['priority']%`：Case `High`→高，Case `Medium`→中，Default→低；
   - 「将文本写入文件」追加明细行，UTF-8；
7. 循环结束。

> 说明：PAD 的流编辑/运行只能在图形界面完成（底层是云端编码包，不手改）。本次由 AI 直接操作 PAD 界面完成并验证；源码级只有脚本和文档进 Git。
> 注意：原流上的断点已通过 Debug → 删除所有断点清空；若运行停在某一步，先检查是否命中断点。

## 4. PL-900

PL-900 模块 1–2 笔记与自测见 [pl-900-notes.md](pl-900-notes.md)。

## 5. 关联

- Power Platform 全景 / 许可 / 环境 / ALM：[powerplatform-fundamentals.md](powerplatform-fundamentals.md)
- 阶段二架构与 Tenant Day 清单：[stage2-architecture.md](stage2-architecture.md)
- 本地 Dataverse v2 原型（四表 / 关系 / BR-01~03 / 最小 API）：[dataverse-prototype.md](dataverse-prototype.md)
- 现有 API 数据模型见 `src/Maintenance.Api/Data`。
