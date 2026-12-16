# 本地 Dataverse v2.3 原型（.NET 10 + EF Core SQLite）

> 边界：无 M365/Entra 租户，不创建云端 Dataverse 环境；本原型把
> [powerplatform-data-model.md](powerplatform-data-model.md) 的四表 v2 模型落到本地 .NET 10 + EF Core SQLite。
> v2.1 补充了**部门/BU 记录范围、字段级权限、审批↔关闭联动、High 降级取消审批**；
> v2.2 补充了**重开 High 必须重新审批、EF Core 迁移、乐观并发（Version）、TicketNumber 并发重试、关闭校验 409 子错误码、PAD 对账进入 dotnet test/CI**；
> v2.3（Week17）补充了**最小审批工作台 `/demo.html`、一键演示脚本、`/api/users` 范围收窄（P1）与三张工作台截图**。
> **不是生产实现，也不是云端 Dataverse 替代品。**

## 1. 设计摘要

- 项目位置：`src/DataversePrototype`（Minimal API，端口 18090）+ `tests/DataversePrototype.Tests`（xUnit）。
- 数据库：SQLite 本地文件 `dataverse-prototype.db`（`.gitignore` 已忽略 `*.db`）。
- 建库方式（v2.2）：**EF Core 迁移**——启动时 `Database.Migrate()` + 幂等种子，不再使用 `EnsureCreated`；迁移文件在 `src/DataversePrototype/Data/Migrations/` 入库（`InitialCreate` + ModelSnapshot）。
- 四张表：`mnt_User`、`mnt_Ticket`、`mnt_TicketHistory`、`mnt_Approval`，表名与列名统一 `mnt_` 前缀。
- 实体：`MntUser` / `MntTicket` / `MntTicketHistory` / `MntApproval`，主键 `Guid`，枚举按字符串存储（英文内部值）。
- Demo 身份：请求头 `X-Demo-User: employee | engineer | admin`，**仅本地演示角色范围，不是生产认证**。
- 规则：BR-01 / BR-02 / BR-03 + 字段级权限 + 审批生命周期（Pending / Approved / Rejected / Cancelled）+ BR-04（仅 Admin 可重开；重开 High 必须重新审批）。
- 并发（v2.2）：`mnt_Ticket.mnt_Version` 乐观并发版本号（每次写操作 +1，EF 以原始版本作为 UPDATE 条件）；`TicketNumber = Max+1` 撞唯一索引或 SQLite 写锁时清理跟踪并重试。
- 工作台（v2.3）：`src/DataversePrototype/wwwroot/demo.html` 原生静态页（不引框架），由 `UseStaticFiles` 提供，`/` 重定向到 `/demo.html`。
- 一键演示（v2.3）：`scripts/run-local-demo.ps1`。

## 2. 表与关系

| 实体 | 表 | 关键列 |
| --- | --- | --- |
| `MntUser` | `mnt_User` | `mnt_Id`、`mnt_EmployeeNo`（唯一）、`mnt_Name`、`mnt_Email`、`mnt_Role`、`mnt_Department` |
| `MntTicket` | `mnt_Ticket` | `mnt_Id`、`mnt_TicketNumber`（唯一）、`mnt_Title`、`mnt_Device`、`mnt_Department`（v2.1 工单归属部门）、`mnt_Status`、`mnt_Priority`、`mnt_RequesterId`、`mnt_AssigneeId`、`mnt_CreatedAt`、`mnt_ClosedAt`、`mnt_ApprovalRequired`、`mnt_Version`（v2.2 乐观并发版本号） |
| `MntTicketHistory` | `mnt_TicketHistory` | `mnt_Id`、`mnt_TicketId`、`mnt_Action`、`mnt_ChangedById`、`mnt_ChangedAt`、`mnt_Note` |
| `MntApproval` | `mnt_Approval` | `mnt_Id`、`mnt_TicketId`、`mnt_ApproverId`、`mnt_Decision`、`mnt_Comment`、`mnt_CreatedAt`、`mnt_DecidedAt` |

关系（6 条，按 v2 模型）：

| 关系 | 外键 | 可空 | 删除行为（SQLite 近似） |
| --- | --- | --- | --- |
| `mnt_User` → `mnt_Ticket`（Requester 报修人） | `mnt_RequesterId` | 否 | `Restrict` |
| `mnt_User` → `mnt_Ticket`（Assignee 负责人） | `mnt_AssigneeId` | 是 | `SetNull`（Remove Link 近似） |
| `mnt_Ticket` → `mnt_TicketHistory` | `mnt_TicketId` | 否 | `Restrict` |
| `mnt_User` → `mnt_TicketHistory`（ChangedBy） | `mnt_ChangedById` | 是 | `SetNull`（Remove Link 近似） |
| `mnt_Ticket` → `mnt_Approval` | `mnt_TicketId` | 否 | `Restrict` |
| `mnt_User` → `mnt_Approval`（Approver） | `mnt_ApproverId` | 否 | `Restrict` |

> 同一张 `mnt_Ticket` 上有两个指向 `mnt_User` 的 Lookup，EF 关系配置里用
> `HasOne(t => t.Requester).WithMany(u => u.RequestedTickets)` 与
> `HasOne(t => t.Assignee).WithMany(u => u.AssignedTickets)` 明确区分。

Choice 取值：`mnt_Status` = `Open / InProgress / Closed`；`mnt_Priority` = `High / Medium / Low`；
`mnt_Role` = `Employee / Engineer / Admin`；`mnt_Action` = `Created / Assigned / StatusChanged / Commented / Closed`；
`mnt_Decision` = `Pending / Approved / Rejected / Cancelled`（`Cancelled` 为 v2.1 扩展，用于 High 降级时取消待审批）。

## 3. 种子数据

- 3 个演示账号（`mnt_EmployeeNo` 即 `X-Demo-User` 取值）：
  - `employee`（张伟，Employee，部门 **Production**）
  - `engineer`（李强，Engineer，部门 **Facility**）
  - `admin`（王敏，Admin，部门 **Facility**）
- 8 条工单与 `samples/powerplatform/tickets.csv` 对齐（编号 1–8，标题/设备/状态/优先级/时间一致）；报修人分散到三个账号，便于演示部门范围：
  - `#1`、`#5`、`#7`：employee 报修（Production）、High + Open → `ApprovalRequired = true`，各生成 1 条 `Pending` 审批（审批人 `admin`）；
  - `#2`、`#6`：engineer 报修（Facility）、InProgress，负责人 `engineer`；
  - `#3`：employee 报修、Closed（High，不触发审批）；
  - `#4`、`#8`：admin 报修（Facility）、Closed（Low）；
  - 同步写入 `Created` / `Assigned` / `StatusChanged` / `Closed` 历史记录；
  - v2.1：`mnt_Ticket.mnt_Department` 在创建时取报修人部门（Production / Facility），后续报修人部门变化不影响已有工单的归属范围。

## 4. 业务规则与服务层（v2.2 / v2.3）

服务层 `Services/TicketService.cs` 负责全部规则；违背时抛 `TicketRuleException`，API 层统一映射为 ProblemDetails（`extensions.code` 取细分错误码，缺省用 Kind）：

| 规则 | 触发条件 | 行为 | 返回状态码 / code |
| --- | --- | --- | --- |
| **BR-01** | 状态 → `Closed` | `ClosedAt` 必填：显式传入则使用传入值，未传则自动取当前 UTC 时间；已关闭后禁止修改标题 / 设备 / 优先级 / 负责人 | 409 |
| **BR-02** | 状态 → `InProgress` | 必须有 `Assignee`，否则拒绝 | 400 |
| **BR-03** | `Priority = High` 且 `Status = Open` | 创建为 High + Open，或 Open 状态下升级为 High：`ApprovalRequired = true` 并生成一条 `Pending` 审批记录（已有 Pending 则不重复生成） | —（自动生效） |
| **审批↔关闭联动** | `ApprovalRequired = true` 且状态 → `Closed` | 最新审批（按 `CreatedAt` 倒序）必须为 `Approved`；否则 409 并按原因细分：`approval_pending`（Pending）/ `approval_rejected`（Rejected）/ `approval_missing`（无记录或 Cancelled 等无效状态） | 409 |
| **重开重新审批（v2.2）** | `Closed` 改回 `Open/InProgress` | 仅 `Admin` 可重开；清空 `ClosedAt`、写历史。**High 工单**：置 `ApprovalRequired = true`、新建 `Pending` 审批（`CreatedAt` 取已有审批 max+1ms 保证最新）并写历史；旧审批保留作审计，最新为 Pending 所以再次关闭被 409 拦截，审批通过后可关闭。**Medium/Low**：`ApprovalRequired = false`，可直接关闭 | 403（非 Admin） |
| **重发审批** | 最新审批为 `Rejected` | 仅 `Admin` 可重新发起审批：生成新的 `Pending` 记录并写历史；`Pending` / `Approved` / 无需审批 / 已关闭均拒绝 | 403 / 409 |
| **High 降级取消审批** | `Priority` 从 `High` 降为 `Medium` / `Low` | 仅 `Admin` 可执行：清空 `ApprovalRequired`、把 `Pending` 审批置为 `Cancelled`（写 `DecidedAt`）、写历史；之后按普通工单关闭 | 403（非 Admin） |
| **字段级权限** | `Employee` 调用 `PUT /api/tickets/{id}` | 只能改自己未关闭工单的 `Title` / `Device`；修改 `Priority` → 403 | 403 |
| **权限** | — | 分配/改状态仅 `Engineer` / `Admin`；关闭与审批仅 `Admin`；`Employee` 只能查看/修改自己创建的工单 | 403 |
| **乐观并发（v2.2）** | 写请求携带过期 `Version`，或 EF UPDATE 影响 0 行（`DbUpdateConcurrencyException`） | 拒绝写入并返回 409 `concurrency_conflict`，不静默覆盖；所有写操作成功后 `mnt_Version++` | 409 / `concurrency_conflict` |
| **TicketNumber 并发（v2.2）** | 并发创建撞 `mnt_TicketNumber` 唯一索引（SQLite 19）或写锁忙（5/6） | `ChangeTracker.Clear()` 清理本次新增实体后重新取号重试（最多 8 次，退避 15ms×(n+1)）；耗尽返回 409 `ticket_number_conflict` | 409 / `ticket_number_conflict` |
| **用户列表范围（v2.3 P1）** | `GET /api/users` | 按演示身份收窄：`Employee` 只看自己；`Engineer` 看本部门（种子 Facility = engineer/admin）；`Admin` 看全部 | 200 |
| **历史** | 创建 / 分配 / 状态变更 / 审批 / 更新字段 / 降级取消审批 / 重开重新审批 | 写入 `mnt_TicketHistory`（`Created` / `Assigned` / `StatusChanged` / `Closed` / `Commented`） | — |

审批决策只接受 `Approved` / `Rejected`；传入 `Pending` / `Cancelled` 返回 400。

关闭校验 409 子错误码（v2.2 P1）在 ProblemDetails 的 `extensions.code` 中返回：

| code | 场景 |
| --- | --- |
| `approval_pending` | 最新审批为 Pending（含重开 High 后自动新建的 Pending） |
| `approval_rejected` | 最新审批为 Rejected |
| `approval_missing` | `ApprovalRequired = true` 但审批记录缺失或最新审批非 Pending/Rejected/Approved（如 Cancelled） |
| `concurrency_conflict` | 版本过期 / EF 并发冲突 |
| `ticket_number_conflict` | 创建工单获取编号重试耗尽 |

## 5. 角色范围与字段权限（列表 / 详情 / 历史 / 审批 / 写操作一致）

| 身份 | 可见/可操作范围 | 写权限 |
| --- | --- | --- |
| `employee` | 仅自己创建的工单（种子 4 条：`#1/#3/#5/#7`）；他人详情 / 历史 / 审批均 403；`/api/users` 只有自己 | 创建（只能为自己）；修改自己**未关闭**工单的 `Title` / `Device`；不能改 `Priority`，不能分配 / 改状态 / 关闭 / 审批 |
| `engineer` | **本部门**（按工单 `mnt_Department`，创建时取报修人部门）且状态为 `Open` / `InProgress` 的工单（种子 2 条：`#2/#6`）；跨部门或已关闭的详情 / 历史 / 审批均 403；`/api/users` 为本部门用户（admin、engineer） | 仅在本范围内：分配、更新标题/设备/优先级（非降级 High）、改状态；不能关闭 / 审批 / 重开 / 降级 High |
| `admin` | 全部（8 条）；`/api/users` 全部 3 个用户 | 全部；包含关闭、审批、重发审批、降级取消审批、重开 |

> 范围校验统一通过 `CanView` / `ApplyScope` 实现：列表、详情、历史、审批查询与 `Update` / `Assign` / `ChangeStatus` 写操作使用同一判定。
> 优先级：对 Engineer 而言，范围之外（跨部门或 Closed）先返回 403；范围内的 Closed 修改由 Admin 触发 BR-01 409。

## 6. 最小 API

所有 `/api/*` 端点都需要 `X-Demo-User` 请求头（缺失或未知返回 401 ProblemDetails）；`/health`、`/demo.html`（及 `/` 重定向）匿名开放。
`TicketDto` 末尾返回 `version`；更新/分配/状态/审批/重发请求可带可选 `version` 做快速失败（不传时仍由 EF 并发令牌兜底）。

| 方法 | 路径 | 说明 | 主要成功码 |
| --- | --- | --- | --- |
| GET | `/health` | 存活检查 | 200 |
| GET | `/` | 重定向到 `/demo.html`（最小审批工作台） | 302 |
| GET | `/demo.html` | 原生静态工作台页面（无框架） | 200 |
| GET | `/api/users` | 按演示身份范围列出用户（Employee 自己 / Engineer 本部门 / Admin 全部） | 200 |
| GET | `/api/tickets?status=&priority=` | 按演示身份范围查询工单，可按状态/优先级筛选 | 200 |
| GET | `/api/tickets/{id}` | 工单详情（含历史、审批与 `version`） | 200 |
| GET | `/api/tickets/{id}/history` | 工单历史 | 200 |
| GET | `/api/tickets/{id}/approvals` | 工单审批记录 | 200 |
| POST | `/api/tickets` | 创建工单（`title`、`device`、`priority`、可选 `requesterId`）；编号冲突自动重试 | 201 |
| PUT | `/api/tickets/{id}` | 更新标题 / 设备 / 优先级（BR-01 / BR-03 / 降级取消审批 / 字段权限 / 并发） | 200 |
| POST | `/api/tickets/{id}/assign` | 分配负责人（`assigneeId`，可选 `version`） | 200 |
| POST | `/api/tickets/{id}/status` | 状态流转（`status`、可选 `closedAt` / `note` / `version`；High 关闭校验审批，重开 High 重新审批） | 200 |
| POST | `/api/tickets/{id}/approvals` | 审批（`decision`：`Approved` / `Rejected`，可选 `approvalId` / `comment` / `version`） | 200 |
| POST | `/api/tickets/{id}/approvals/resubmit` | Admin 对 `Rejected` 审批重新发起（生成新的 `Pending`，可选 `version`） | 200 |

错误统一 ProblemDetails（`application/problem+json`，带 `code` 扩展：`validation` / `forbidden` / `notfound` / `conflict` 或细分码 `approval_pending` / `approval_rejected` / `approval_missing` / `concurrency_conflict` / `ticket_number_conflict`）：
400 业务校验、401 缺少/未知演示身份、403 越权、404 不存在、409 规则冲突（审批未通过关闭、关闭后修改、重复审批、并发冲突、编号冲突、同状态流转等）。

## 7. 最小审批工作台 `/demo.html`（v2.3）

`src/DataversePrototype/wwwroot/demo.html` 是单文件原生静态页（纯 HTML/CSS/JS，无第三方框架/CDN，随 Web SDK 内容根 `wwwroot` 提供）：

- **身份切换**：顶部 `admin / employee / engineer` 按钮，切换后所有请求带对应 `X-Demo-User` 头并刷新列表范围。
- **High + 未闭环**：左侧固定展示 `priority=High` 且 `status != Closed` 的工单编号 chips（admin 下为 `#1 #5 #7`），下方展示当前身份可见的全部工单。
- **工单详情**：设备、部门、报修人、负责人、优先级、状态、是否需审批、`Version`、`ClosedAt`，以及审批记录表与历史记录表。
- **操作按钮**：审批通过 / 审批驳回 / 重新发起审批 / 关闭工单 / 重开工单（带可选审批意见；仅 Admin 可操作，其他人按钮禁用；请求携带当前 `Version`）。
- **409 子错误码可见**：结果区显示如 `409 approval_pending 审批未通过（Pending）的 High 工单不能关闭，请先完成审批`；成功显示 `HTTP 200 关闭工单成功：工单 #1 状态 Closed`。页面兼容 ProblemDetails 顶层 `code` 与 `extensions.code`。
- 左侧附「演示提示」5 步操作指引，便于现场演示。

实测截图（Playwright + 本机 Edge，`-KeepRunning` 启动的原型）：

| 截图 | 说明 |
| --- | --- |
| ![admin 列表](images/demo-workbench-admin.png) | admin 视角：High + 未闭环 `#1 #5 #7`，选中 `#1`（Pending 审批） |
| ![409 approval_pending](images/demo-workbench-409-approval-pending.png) | 直接关闭 `#1` → 红色结果区显示 `409 approval_pending` |
| ![关闭成功](images/demo-workbench-closed.png) | 审批通过后再关闭 → `HTTP 200 关闭工单成功`，状态 `Closed` |

## 8. 一键演示脚本 `scripts/run-local-demo.ps1`（v2.3）

一条命令完成：构建原型 → 用全新空 SQLite 库启动 API（`Database.Migrate()` + 幂等种子）→ `/health` → 检查 `/demo.html` HTTP 200 → 运行 PAD ↔ API 对账脚本并断言 `1,5,7` PASS → 打印工作台地址：

```powershell
# 默认：演示完成后自动停止 API 进程（退出码 0=成功，1=失败）
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1

# 保留 API 继续运行（用于手工打开工作台/截图），脚本会打印 PID 与停止命令
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning

# 可选参数：端口 / 构建配置
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -Port 18090 -Configuration Release
```

实测输出（默认模式，退出码 0）：

```text
STEP 1/4: building DataversePrototype ...
STEP 2/4: starting API on a fresh empty database (EF Core Migrate + seed) ...
HEALTH: http://127.0.0.1:18090/health -> Healthy
DB: C:\Users\LENOVO~1\AppData\Local\Temp\dataverse-demo-3bedac15de35462c81e3581c4f37dfed.db
STEP 3/4: checking /demo.html ...
PAGE: http://127.0.0.1:18090/demo.html -> HTTP 200
STEP 4/4: PAD <-> API reconciliation (expected 1,5,7) ...
CSV ids: 1,5,7
API ids: 1,5,7
PASS: PAD CSV and API High+unclosed match expected 1,5,7
RECONCILE: PASS
WORKBENCH: http://127.0.0.1:18090/demo.html
CLEANUP: API process stopped (PID=5692)
```

`-KeepRunning` 模式实测：脚本退出后 `GET /health` 仍返回 `Healthy`，并打印 `KEEP: API still running (PID=...)`。

> 脚本以项目目录作为工作目录启动构建产物，确保 ASP.NET Core 内容根能解析 `wwwroot\demo.html`；每次使用新的临时空库，天然验证 EF Core 迁移。

## 9. PAD ↔ API 对账（脚本 + CI 测试）

`scripts/verify-pad-high-open.ps1` 读取 PAD Excel 流输出的 CSV（默认 `high-priority-open-2026-12-13.csv`，取 `ticketId` 列），
调用本地 API `GET /api/tickets?priority=High` 并过滤 `status != Closed`，比对两边集合且期望为 `#1/#5/#7`：

```powershell
# 先启动原型（18090）或直接运行 run-local-demo.ps1
dotnet run --project src/DataversePrototype --launch-profile http
# 再运行对账（PowerShell 5.1 可直接跑）
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-high-open.ps1
```

匹配失败或 API 无法访问时退出码为 1，并输出 `FAIL:` 原因。

**对账进入 `dotnet test` / CI**——`tests/DataversePrototype.Tests/PadCsvConsistencyTests.cs` 直接从仓库根读取同一份 CSV，
通过 `WebApplicationFactory` 调 API（admin 身份 `GET /api/tickets?priority=High` 过滤未闭环），断言 CSV 与 API 两边均为 `[1,5,7]`，
随 `dotnet test` 自动执行，无需手工启动 API。

## 10. 5 步演示脚本（Week17 / 阶段三准备）

前置：执行 `powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning`，记下输出的 `WORKBENCH` 地址（默认 `http://127.0.0.1:18090/demo.html`）。

1. **启动与自检**：脚本完成迁移启动、健康检查、工作台 200、PAD↔API 对账 PASS（`1,5,7`），并打印工作台地址；`-KeepRunning` 保留 API。
2. **admin 列表**：打开工作台，默认身份 `admin`；左侧「High + 未闭环（期望 #1 / #5 / #7）」chips 显示 `#1 #5 #7`，自动选中 `#1`（High + Open + Pending 审批）。截图：[demo-workbench-admin.png](images/demo-workbench-admin.png)。
3. **直接关闭被拦截**：保持 `#1`，点「关闭工单」→ 红色结果区显示 `409 approval_pending`（审批未通过（Pending）的 High 工单不能关闭）。截图：[demo-workbench-409-approval-pending.png](images/demo-workbench-409-approval-pending.png)。
4. **审批通过后关闭**：点「审批通过」（审批记录变 `Approved`，版本递增），再点「关闭工单」→ 绿色 `HTTP 200 关闭工单成功：工单 #1 状态 Closed`，`ClosedAt` 有值，`#1` 从 High + 未闭环列表消失（剩 `#5 #7`）。截图：[demo-workbench-closed.png](images/demo-workbench-closed.png)。
5. **重开与角色范围**：点「重开工单」→ 工单回到 `Open`、自动新建 `Pending` 审批并写入历史（再次关闭会 409）；切换 `employee` / `engineer` 身份，列表与 `/api/users` 按角色收窄，非 Admin 操作按钮禁用。可选：对 High 工单先「审批驳回」→ 关闭得到 409 `approval_rejected` → 点「重新发起审批」生成新 `Pending`。

## 11. 运行与测试

```powershell
# 方式一：一键演示（推荐，见第 8 节）
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1

# 方式二：手动运行原型（默认 http://localhost:18090，数据库 dataverse-prototype.db）
# 启动时执行 Database.Migrate() 建库/升级 + 幂等种子
dotnet run --project src/DataversePrototype --launch-profile http

# 跑测试（每个测试用临时 SQLite 文件执行 Migrate；API 测试用 WebApplicationFactory 临时库）
dotnet test tests/DataversePrototype.Tests -c Release

# 新增迁移（改动实体/关系后）
dotnet ef migrations add <Name> --project src/DataversePrototype --output-dir Data/Migrations
```

curl 示例（bash）：

```bash
BASE=http://localhost:18090

curl $BASE/health
curl -H "X-Demo-User: admin" $BASE/api/tickets
curl -H "X-Demo-User: engineer" $BASE/api/tickets        # 仅本部门 Open/InProgress
curl -H "X-Demo-User: employee" $BASE/api/users           # 仅自己
curl -H "X-Demo-User: engineer" $BASE/api/users           # 本部门用户（admin、engineer）
curl -H "X-Demo-User: admin" $BASE/api/users              # 全部 3 个用户

# 创建 High + Open（BR-03 自动生成 Pending 审批）
curl -X POST $BASE/api/tickets \
  -H "X-Demo-User: employee" -H "Content-Type: application/json" \
  -d '{"title":"冷却泵异响","device":"EQ-200","priority":"High"}'

# 审批前关闭 High → 409 approval_pending；审批通过后可关闭
curl -X POST $BASE/api/tickets/<ticketId>/approvals \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" \
  -d '{"decision":"Approved","comment":"同意"}'
curl -X POST $BASE/api/tickets/<ticketId>/status \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" -d '{"status":"Closed"}'

# v2.2 乐观并发：带过期 version 更新 → 409 concurrency_conflict
curl -X PUT $BASE/api/tickets/<ticketId> \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" \
  -d '{"title":"并发测试","version":1}'

# v2.2 Admin 重开 High → 自动新建 Pending，再次关闭 409 approval_pending
curl -X POST $BASE/api/tickets/<ticketId>/status \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" -d '{"status":"Open"}'

# Rejected 后重发审批
curl -X POST $BASE/api/tickets/<ticketId>/approvals/resubmit -H "X-Demo-User: admin"

# Admin 降级 High → Medium（清 ApprovalRequired、取消 Pending、写历史），之后可按普通工单关闭
curl -X PUT $BASE/api/tickets/<ticketId> \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" -d '{"priority":"Medium"}'
```

## 12. 测试与规则映射（73 个测试）

| 测试文件 | 数量 | 覆盖 |
| --- | --- | --- |
| `ModelTests` | 2 | 四张表名、两个 User→Ticket 外键与 Restrict/SetNull 删除行为、Ticket/Approval 的 Restrict；种子 3 用户 + 8 工单 + 3 待审批 + 部门（含工单归属部门）+ InProgress/Closed 约束 |
| `TicketServiceTests` | 41 | BR-01/02/03；v2.1 部门范围（跨部门/本部门 Closed 的详情/历史/审批/写操作 403、Employee 代建 403、报修人部门变更不导致工单范围漂移）、字段级权限（Title/Device 可改、Priority 403、Closed Title 409）、审批↔关闭联动（Pending/Rejected 409、Approved 可关闭）、Rejected 重发审批（仅 Admin，重复/无需审批 409）、High 降级取消审批（Cancelled + 历史 + 普通关闭、Engineer 降级 403）、审批通过与驳回/重复审批、简化 BR-04 重开、范围查询；v2.3 新增 `GetUsers` 范围（Employee 自己 / Engineer 本部门 / Admin 全部） |
| `ApiTests` | 19 | `/health`、401 演示身份、三种身份列表范围（8/4/2）、字段权限 API、High 创建→关闭 409→审批→关闭、Rejected→重发→审批→关闭 E2E、降级取消审批→关闭 E2E、跨部门详情/历史/审批/写操作 403、创建→分配→InProgress→关闭全流程、规则错误码 400/403/409；v2.2 新增：重开 High 需重新审批 E2E、重开 Medium 直接关闭、同版本并发一个 200 一个 409 无静默覆盖、并发创建编号唯一、关闭 409 细分错误码；v2.3 新增：`/api/users` 范围收窄、`/demo.html` 静态页内容、`/` 重定向 |
| `MigrationTests` | 1 | 空库 `MigrateAsync` 建四表、唯一索引（`IX_mnt_User_mnt_EmployeeNo` / `IX_mnt_Ticket_mnt_TicketNumber`）、`mnt_Version` 列、外键删除行为（RESTRICT / SET NULL），且迁移后可写入种子（3 用户/8 工单/3 审批） |
| `ReliabilityTests` | 9 | v2.2 重开策略（High 重开新建 Pending 并拦截关闭、旧审批保留审计、审批后可关闭；Medium 直接关闭；High 重开 InProgress 无负责人被 BR-02 拒）；乐观并发（过期 version 409 不覆盖、两个 DbContext 并发更新一个成功一个并发异常）；并发创建（4 并发不重复编号）；关闭 409 细分（pending/rejected/missing） |
| `PadCsvConsistencyTests` | 1 | PAD Excel 流输出 CSV（`#1/#5/#7`）与 admin 调 API `High + 未闭环` 结果一致，随 `dotnet test` / CI 自动执行 |

## 13. 本机冒烟记录

### Week17（2026-12-16，v2.3）

一键演示脚本（默认模式，退出码 0）：

```text
STEP 1/4: building DataversePrototype ...
STEP 2/4: starting API on a fresh empty database (EF Core Migrate + seed) ...
HEALTH: http://127.0.0.1:18090/health -> Healthy
PAGE: http://127.0.0.1:18090/demo.html -> HTTP 200
CSV ids: 1,5,7
API ids: 1,5,7
PASS: PAD CSV and API High+unclosed match expected 1,5,7
RECONCILE: PASS
WORKBENCH: http://127.0.0.1:18090/demo.html
CLEANUP: API process stopped (PID=5692)
```

`-KeepRunning` 模式（端口 18091）：脚本退出后再次请求 `/health` 返回 `Healthy`，确认进程保留。

工作台浏览器 E2E（Playwright + 本机 Edge，无框架静态页）：

```text
TITLE=#1 空压机异响
CHIPS=#1#5#7
BLOCKED=409 approval_pending 审批未通过（Pending）的 High 工单不能关闭，请先完成审批
CLOSED_MSG=HTTP 200 关闭工单成功：工单 #1 状态 Closed
STATUS=Closed
```

三张截图为 `docs/images/demo-workbench-admin.png`、`docs/images/demo-workbench-409-approval-pending.png`、`docs/images/demo-workbench-closed.png`。

### Week16（2026-12-16，v2.2）

真实运行 `http://localhost:18090`（临时 SQLite `dataverse-prototype-week16-smoke2.db`）结果：

```text
TABLES= ['mnt_Approval', 'mnt_Ticket', 'mnt_TicketHistory', 'mnt_User']
MIGRATIONS= 1
VERSION_COLS= ['mnt_Version']
VERSION_INITIAL= 1
SAME_VERSION= 200 409 concurrency_conflict
CLOSE_PENDING= 409 approval_pending
PAD reconcile -> PASS: PAD CSV and API High+unclosed match expected 1,5,7
```

### Week15（2026-12-16，v2.1）

真实运行 `http://localhost:18090`（临时 SQLite 文件）结果：

```text
SCOPE admin=8 employee=4 engineer=2 eng_ids=2,6
CROSS_DEPT_DETAIL=403
CROSS_DEPT_STATUS=403
EMP_PRIORITY=403
EMP_TITLE=200
CLOSE_PENDING=409
REJECT=200
CLOSE_REJECTED=409
RESUBMIT=200
APPROVE=200
CLOSE_APPROVED=200 status=Closed
DOWNGRADE#5=200 required=False approval=Cancelled
CLOSE_DOWNGRADED=200 status=Closed
```

PAD ↔ API 对账脚本输出（v2.1 脚本实测；v2.2 起同一比对已进入 `dotnet test`）：

```text
CSV    : D:\work\dotnet-m365-learning\high-priority-open-2026-12-13.csv
CSV ids: 1,5,7
API ids: 1,5,7
  match ticket #1 device=EQ-001 status=Open priority=High
  match ticket #5 device=EQ-021 status=Open priority=High
  match ticket #7 device=EQ-040 status=Open priority=High
PASS: PAD CSV and API High+unclosed match expected 1,5,7
```

## 14. 与云端 Dataverse 的差异 / 已知限制

- **认证**：`X-Demo-User` 仍是演示身份头，没有 JWT、Entra ID、签名或防伪造；云端应使用 Entra ID + 安全角色。
- **规则载体**：规则写在应用服务层；云端应优先用 Dataverse Business Rule / 计算列 / 插件 / Power Automate，并按需配合安全角色；字段级权限可由列级安全 + 表单脚本/命令实现。
- **删除行为**：SQLite 用 `Restrict` / `SetNull` 近似 Dataverse 的 Restrict / Remove Link；`Cascade` 未使用（保护审计轨迹）。
- **角色范围**：用 `mnt_Ticket.mnt_Department`（创建时取报修人 `mnt_User.mnt_Department`）文本做部门近似（Engineer 仅本部门 Open/InProgress），没有真正的 Business Unit 实体、父子 BU 层级与记录共享。`/api/users` 已在 v2.3 收窄（Employee 自己 / Engineer 本部门 / Admin 全部），但同样基于文本部门。
- **审批**：`Cancelled` 是 v2.1 原型扩展；重开 High 重新审批在云端可用流/插件在状态变为 Open 时新建审批行实现（或审批记录按轮次分组）；需同步写入 v2.1/v2.2 设计文档。
- **表结构治理**：原型已改用 EF Core 迁移（`Data/Migrations` 入库）；目前只有 `InitialCreate`，由旧 `EnsureCreated` 建出的数据库没有 `__EFMigrationsHistory`，直接 `Migrate` 会因表已存在失败：本地原型可删除旧 `dataverse-prototype.db` 重建，或手工补 baseline（把 `InitialCreate` 标记为已应用）；云端由解决方案（Unmanaged/Managed）+ 发布管线管理。
- **并发与事务**：原型用整型 `mnt_Version` 乐观并发（UPDATE 条件带旧版本）；Dataverse 对应机制是行版本/ETag 或并发插件，语义相近但实现不同。服务内多步写仍以单次 `SaveChanges` 语义为主，未显式包事务；如后续要求强一致可引入显式事务并补回滚测试。
- **编号并发**：`TicketNumber = Max+1` + 唯一索引 + 重试仅适用于 SQLite 单机演示；云端应使用 Dataverse 自动编号列（AutoNumber）。
- **审计**：原型没有 Dataverse 的 Audit History / 列级审计开关；历史表只记录业务动作。
- **后续**：真实云端 Dataverse 落地仍「待租户」；PL-900 自测与演示视频后置；阶段三可复用 v2.3 工作台、一键演示脚本、三张截图与 5 步演示步骤。

## 15. 关联

- Dataverse 四表模型 v2 / v2.1 规则：[powerplatform-data-model.md](powerplatform-data-model.md)（§1.9）
- PAD 日报与 Excel 流：[powerplatform-data-model.md](powerplatform-data-model.md) 第 2–3 节、[pad-excel-flow.md](pad-excel-flow.md)
- 对账脚本：`scripts/verify-pad-high-open.ps1`；一键演示：`scripts/run-local-demo.ps1`；CI 对账测试：`tests/DataversePrototype.Tests/PadCsvConsistencyTests.cs`
- 工作台：`src/DataversePrototype/wwwroot/demo.html`；截图：`docs/images/demo-workbench-admin.png`、`docs/images/demo-workbench-409-approval-pending.png`、`docs/images/demo-workbench-closed.png`
- Power Platform 全景与 ALM：[powerplatform-fundamentals.md](powerplatform-fundamentals.md)
