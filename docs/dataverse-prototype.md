# 本地 Dataverse v2.1 原型（.NET 10 + EF Core SQLite）

> 边界：无 M365/Entra 租户，不创建云端 Dataverse 环境；本原型把
> [powerplatform-data-model.md](powerplatform-data-model.md) 的四表 v2 模型落到本地 .NET 10 + EF Core SQLite。
> v2.1 在 v2 的 BR-01/02/03 基础上补充：**部门/BU 记录范围、字段级权限、审批↔关闭联动、High 降级取消审批**。
> **不是生产实现，也不是云端 Dataverse 替代品。**

## 1. 设计摘要

- 项目位置：`src/DataversePrototype`（Minimal API，端口 18090）+ `tests/DataversePrototype.Tests`（xUnit）。
- 数据库：SQLite 本地文件 `dataverse-prototype.db`（`.gitignore` 已忽略 `*.db`；启动时 `EnsureCreated` + 幂等种子）。
- 四张表：`mnt_User`、`mnt_Ticket`、`mnt_TicketHistory`、`mnt_Approval`，表名与列名统一 `mnt_` 前缀。
- 实体：`MntUser` / `MntTicket` / `MntTicketHistory` / `MntApproval`，主键 `Guid`，枚举按字符串存储（英文内部值）。
- Demo 身份：请求头 `X-Demo-User: employee | engineer | admin`，**仅本地演示角色范围，不是生产认证**。
- 规则：BR-01 / BR-02 / BR-03 + 字段级权限 + 审批生命周期（Pending / Approved / Rejected / Cancelled）+ 简化的 BR-04（仅 Admin 可重开并清空 `ClosedAt`）。

## 2. 表与关系

| 实体 | 表 | 关键列 |
| --- | --- | --- |
| `MntUser` | `mnt_User` | `mnt_Id`、`mnt_EmployeeNo`（唯一）、`mnt_Name`、`mnt_Email`、`mnt_Role`、`mnt_Department` |
| `MntTicket` | `mnt_Ticket` | `mnt_Id`、`mnt_TicketNumber`（唯一）、`mnt_Title`、`mnt_Device`、`mnt_Department`（v2.1 工单归属部门）、`mnt_Status`、`mnt_Priority`、`mnt_RequesterId`、`mnt_AssigneeId`、`mnt_CreatedAt`、`mnt_ClosedAt`、`mnt_ApprovalRequired` |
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

## 4. 业务规则与服务层（v2.1）

服务层 `Services/TicketService.cs` 负责全部规则；违背时抛 `TicketRuleException`，API 层统一映射为 ProblemDetails：

| 规则 | 触发条件 | 行为 | 返回状态码 |
| --- | --- | --- | --- |
| **BR-01** | 状态 → `Closed` | `ClosedAt` 必填：显式传入则使用传入值，未传则自动取当前 UTC 时间；已关闭后禁止修改标题 / 设备 / 优先级 / 负责人 | 409（修改已关闭工单） |
| **BR-02** | 状态 → `InProgress` | 必须有 `Assignee`，否则拒绝 | 400 |
| **BR-03** | `Priority = High` 且 `Status = Open` | 创建为 High + Open，或 Open 状态下升级为 High：`ApprovalRequired = true` 并生成一条 `Pending` 审批记录（已有 Pending 则不重复生成） | —（自动生效） |
| **审批↔关闭联动** | `ApprovalRequired = true` 且状态 → `Closed` | 最新审批必须为 `Approved`；`Pending` / `Rejected`（或无可审批记录）禁止关闭 | 409 |
| **重发审批** | 最新审批为 `Rejected` | 仅 `Admin` 可重新发起审批：生成新的 `Pending` 记录并写历史；`Pending` / `Approved` / 无需审批 / 已关闭均拒绝 | 403 / 409 |
| **High 降级取消审批** | `Priority` 从 `High` 降为 `Medium` / `Low` | 仅 `Admin` 可执行：清空 `ApprovalRequired`、把 `Pending` 审批置为 `Cancelled`（写 `DecidedAt`）、写历史；之后按普通工单关闭 | 403（非 Admin） |
| **BR-04（简化）** | `Closed` 改回 `Open/InProgress` | 仅 `Admin` 可重开，重开时清空 `ClosedAt` | 403（非 Admin） |
| **字段级权限** | `Employee` 调用 `PUT /api/tickets/{id}` | 只能改自己未关闭工单的 `Title` / `Device`；修改 `Priority` → 403 | 403 |
| **权限** | — | 分配/改状态仅 `Engineer` / `Admin`；关闭与审批仅 `Admin`；`Employee` 只能查看/修改自己创建的工单 | 403 |
| **历史** | 创建 / 分配 / 状态变更 / 审批 / 更新字段 / 降级取消审批 | 写入 `mnt_TicketHistory`（`Created` / `Assigned` / `StatusChanged` / `Closed` / `Commented`） | — |

审批决策只接受 `Approved` / `Rejected`；传入 `Pending` / `Cancelled` 返回 400。

## 5. 角色范围与字段权限（列表 / 详情 / 历史 / 审批 / 写操作一致）

| 身份 | 可见/可操作范围 | 写权限 |
| --- | --- | --- |
| `employee` | 仅自己创建的工单（种子 4 条：`#1/#3/#5/#7`）；他人详情 / 历史 / 审批均 403 | 创建（只能为自己）；修改自己**未关闭**工单的 `Title` / `Device`；不能改 `Priority`，不能分配 / 改状态 / 关闭 / 审批 |
| `engineer` | **本部门**（按工单 `mnt_Department`，创建时取报修人部门）且状态为 `Open` / `InProgress` 的工单（种子 2 条：`#2/#6`）；跨部门或已关闭的详情 / 历史 / 审批均 403 | 仅在本范围内：分配、更新标题/设备/优先级（非降级 High）、改状态；不能关闭 / 审批 / 重开 / 降级 High |
| `admin` | 全部（8 条） | 全部；包含关闭、审批、重发审批、降级取消审批、重开 |

> 范围校验统一通过 `CanView` / `ApplyScope` 实现：列表、详情、历史、审批查询与 `Update` / `Assign` / `ChangeStatus` 写操作使用同一判定。
> 优先级：对 Engineer 而言，范围之外（跨部门或 Closed）先返回 403；范围内的 Closed 修改由 Admin 触发 BR-01 409。

## 6. 最小 API

所有 `/api/*` 端点都需要 `X-Demo-User` 请求头（缺失或未知返回 401 ProblemDetails）；`/health` 匿名开放。

| 方法 | 路径 | 说明 | 主要成功码 |
| --- | --- | --- | --- |
| GET | `/health` | 存活检查 | 200 |
| GET | `/api/users` | 列出种子用户（便于拿 Guid） | 200 |
| GET | `/api/tickets?status=&priority=` | 按演示身份范围查询工单，可按状态/优先级筛选 | 200 |
| GET | `/api/tickets/{id}` | 工单详情（含历史与审批） | 200 |
| GET | `/api/tickets/{id}/history` | 工单历史 | 200 |
| GET | `/api/tickets/{id}/approvals` | 工单审批记录 | 200 |
| POST | `/api/tickets` | 创建工单（`title`、`device`、`priority`、可选 `requesterId`） | 201 |
| PUT | `/api/tickets/{id}` | 更新标题 / 设备 / 优先级（BR-01 / BR-03 / 降级取消审批 / 字段权限） | 200 |
| POST | `/api/tickets/{id}/assign` | 分配负责人（`assigneeId`） | 200 |
| POST | `/api/tickets/{id}/status` | 状态流转（`status`、可选 `closedAt` / `note`；High 关闭校验审批） | 200 |
| POST | `/api/tickets/{id}/approvals` | 审批（`decision`：`Approved` / `Rejected`，可选 `approvalId` / `comment`） | 200 |
| POST | `/api/tickets/{id}/approvals/resubmit` | Admin 对 `Rejected` 审批重新发起（生成新的 `Pending`） | 200 |

错误统一 ProblemDetails（`application/problem+json`，带 `code` 扩展：`validation` / `forbidden` / `notfound` / `conflict`）：
400 业务校验、401 缺少/未知演示身份、403 越权、404 不存在、409 规则冲突（审批未通过关闭、关闭后修改、重复审批、同状态流转等）。

## 7. PAD ↔ API 对账脚本

`scripts/verify-pad-high-open.ps1` 读取 PAD Excel 流输出的 CSV（默认 `high-priority-open-2026-12-13.csv`，取 `ticketId` 列），
调用本地 API `GET /api/tickets?priority=High` 并过滤 `status != Closed`，比对两边集合且期望为 `#1/#5/#7`：

```powershell
# 先启动原型（18090）
dotnet run --project src/DataversePrototype --launch-profile http
# 再运行对账（PowerShell 5.1 可直接跑）
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-high-open.ps1
# 可选：指定 CSV / API 地址 / 期望值
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-high-open.ps1 `
  -CsvPath high-priority-open-2026-12-13.csv -ApiBase http://localhost:18090 -DemoUser admin -Expected '1,5,7'
```

匹配失败或 API 无法访问时退出码为 1，并输出 `FAIL:` 原因。

## 8. 运行与测试

```powershell
# 运行原型（默认 http://localhost:18090，数据库 dataverse-prototype.db）
dotnet run --project src/DataversePrototype --launch-profile http

# 跑测试（SQLite 内存库 + WebApplicationFactory 临时库，不依赖本机文件）
dotnet test tests/DataversePrototype.Tests -c Release
```

curl 示例（bash）：

```bash
BASE=http://localhost:18090

curl $BASE/health
curl -H "X-Demo-User: admin" $BASE/api/tickets
curl -H "X-Demo-User: engineer" $BASE/api/tickets        # 仅本部门 Open/InProgress
curl -H "X-Demo-User: admin" $BASE/api/users

# 创建 High + Open（BR-03 自动生成 Pending 审批）
curl -X POST $BASE/api/tickets \
  -H "X-Demo-User: employee" -H "Content-Type: application/json" \
  -d '{"title":"冷却泵异响","device":"EQ-200","priority":"High"}'

# 审批前关闭 High → 409；审批通过后可关闭
curl -X POST $BASE/api/tickets/<ticketId>/approvals \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" \
  -d '{"decision":"Approved","comment":"同意"}'
curl -X POST $BASE/api/tickets/<ticketId>/status \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" -d '{"status":"Closed"}'

# Rejected 后重发审批
curl -X POST $BASE/api/tickets/<ticketId>/approvals/resubmit -H "X-Demo-User: admin"

# Admin 降级 High → Medium（清 ApprovalRequired、取消 Pending、写历史），之后可按普通工单关闭
curl -X PUT $BASE/api/tickets/<ticketId> \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" -d '{"priority":"Medium"}'
```

## 9. 测试与规则映射（51 个测试）

| 测试文件 | 数量 | 覆盖 |
| --- | --- | --- |
| `ModelTests` | 2 | 四张表名、两个 User→Ticket 外键与 Restrict/SetNull 删除行为、Ticket/Approval 的 Restrict；种子 3 用户 + 8 工单 + 3 待审批 + 部门（含工单归属部门）+ InProgress/Closed 约束 |
| `TicketServiceTests` | 38 | BR-01/02/03；v2.1 部门范围（跨部门/本部门 Closed 的详情/历史/审批/写操作 403、Employee 代建 403、报修人部门变更不导致工单范围漂移）、字段级权限（Title/Device 可改、Priority 403、Closed Title 409）、审批↔关闭联动（Pending/Rejected 409、Approved 可关闭）、Rejected 重发审批（仅 Admin，重复/无需审批 409）、High 降级取消审批（Cancelled + 历史 + 普通关闭、Engineer 降级 403）、审批通过与驳回/重复审批、简化 BR-04 重开、范围查询 |
| `ApiTests` | 11 | `/health`、401 演示身份、三种身份列表范围（8/4/2）、字段权限 API、High 创建→关闭 409→审批→关闭、Rejected→重发→审批→关闭 E2E、降级取消审批→关闭 E2E、跨部门详情/历史/审批/写操作 403、创建→分配→InProgress→关闭全流程、规则错误码 400/403/409 |

## 10. 本机冒烟记录（2026-12-16，v2.1）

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

PAD ↔ API 对账脚本输出：

```text
CSV    : D:\work\dotnet-m365-learning\high-priority-open-2026-12-13.csv
CSV ids: 1,5,7
API ids: 1,5,7
  match ticket #1 device=EQ-001 status=Open priority=High
  match ticket #5 device=EQ-021 status=Open priority=High
  match ticket #7 device=EQ-040 status=Open priority=High
PASS: PAD CSV and API High+unclosed match expected 1,5,7
```

## 11. 与云端 Dataverse 的差异 / 已知限制

- **认证**：`X-Demo-User` 只是本地演示角色头，没有 JWT、Entra ID、签名或防伪造；云端应使用 Entra ID + 安全角色。
- **规则载体**：规则写在应用服务层；云端应优先用 Dataverse Business Rule / 计算列 / 插件 / Power Automate，并按需配合安全角色；字段级权限可由列级安全 + 表单脚本/命令实现。
- **删除行为**：SQLite 用 `Restrict` / `SetNull` 近似 Dataverse 的 Restrict / Remove Link；`Cascade` 未使用（保护审计轨迹）。
- **角色范围**：用 `mnt_Ticket.mnt_Department`（创建时取报修人 `mnt_User.mnt_Department`）文本做部门近似（Engineer 仅本部门 Open/InProgress），没有真正的 Business Unit 实体、父子 BU 层级与记录共享。
- **审批**：`Cancelled` 是 v2.1 原型扩展；云端可用 Choice + 流/插件实现，需同步写入 v2.1 设计文档。
- **表结构治理**：`EnsureCreated` 建库而非迁移；云端由解决方案（Unmanaged/Managed）+ 发布管线管理。
- **审计**：原型没有 Dataverse 的 Audit History / 列级审计开关；历史表只记录业务动作。
- **并发与事务**：未做乐观并发（RowVersion）；服务内多次 SaveChanges 未包显式事务。
- **后续（Week 16）**：可补数据库迁移脚本、并发控制、更多 API 端到端测试，以及把对账脚本接入 CI 冒烟；真实云端 Dataverse 落地仍「待租户」。

## 12. 关联

- Dataverse 四表模型 v2 / v2.1 规则：[powerplatform-data-model.md](powerplatform-data-model.md)（§1.9 v2.1 补充）
- PAD 日报与 Excel 流：[powerplatform-data-model.md](powerplatform-data-model.md) 第 2–3 节、[pad-excel-flow.md](pad-excel-flow.md)
- 对账脚本：`scripts/verify-pad-high-open.ps1`
- Power Platform 全景与 ALM：[powerplatform-fundamentals.md](powerplatform-fundamentals.md)
