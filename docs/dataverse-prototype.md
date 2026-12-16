# 本地 Dataverse v2 原型（.NET 10 + EF Core SQLite）

> 边界：无 M365/Entra 租户，不创建云端 Dataverse 环境；本原型把
> [powerplatform-data-model.md](powerplatform-data-model.md) 的四表 v2 模型落到本地 .NET 10 + EF Core SQLite，
> 用于验证表/关系、业务规则 BR-01/02/03、历史与审批记录。**不是生产实现，也不是云端 Dataverse 替代品。**

## 1. 设计摘要

- 项目位置：`src/DataversePrototype`（Minimal API）+ `tests/DataversePrototype.Tests`（xUnit）。
- 数据库：SQLite 本地文件 `dataverse-prototype.db`（`.gitignore` 已忽略 `*.db`；启动时 `EnsureCreated` + 幂等种子）。
- 四张表：`mnt_User`、`mnt_Ticket`、`mnt_TicketHistory`、`mnt_Approval`，表名与列名统一 `mnt_` 前缀。
- 实体：`MntUser` / `MntTicket` / `MntTicketHistory` / `MntApproval`，主键 `Guid`，枚举按字符串存储（英文内部值）。
- Demo 身份：请求头 `X-Demo-User: employee | engineer | admin`，**仅本地演示角色范围，不是生产认证**。
- 规则：BR-01 / BR-02 / BR-03 + Closed 不可改关键字段 + 简化的 BR-04（仅 Admin 可重开并清空 `ClosedAt`）。

## 2. 表与关系

| 实体 | 表 | 关键列 |
| --- | --- | --- |
| `MntUser` | `mnt_User` | `mnt_Id`、`mnt_EmployeeNo`（唯一）、`mnt_Name`、`mnt_Email`、`mnt_Role`、`mnt_Department` |
| `MntTicket` | `mnt_Ticket` | `mnt_Id`、`mnt_TicketNumber`（唯一）、`mnt_Title`、`mnt_Device`、`mnt_Status`、`mnt_Priority`、`mnt_RequesterId`、`mnt_AssigneeId`、`mnt_CreatedAt`、`mnt_ClosedAt`、`mnt_ApprovalRequired` |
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

## 3. 种子数据

- 3 个演示账号（`mnt_EmployeeNo` 即 `X-Demo-User` 取值）：`employee`（张伟，Employee）、`engineer`（李强，Engineer）、`admin`（王敏，Admin），部门均为 `Facility`。
- 8 条工单与 `samples/powerplatform/tickets.csv` 对齐（编号 1–8，标题/设备/状态/优先级/时间一致）；报修人分散到三个账号，便于演示角色范围：
  - `#1`、`#5`、`#7`：High + Open → `ApprovalRequired = true`，各生成 1 条 `Pending` 审批（审批人 `admin`）；
  - `#2`、`#6`：InProgress，负责人 `engineer`；
  - `#3`、`#4`、`#8`：Closed，均带 `ClosedAt`；
  - 同步写入 `Created` / `Assigned` / `StatusChanged` / `Closed` 历史记录。

## 4. 业务规则与服务层

服务层 `Services/TicketService.cs` 负责全部规则；违背时抛 `TicketRuleException`，API 层统一映射为 ProblemDetails：

| 规则 | 触发条件 | 行为 | 返回状态码 |
| --- | --- | --- | --- |
| **BR-01** | 状态 → `Closed` | `ClosedAt` 必填：显式传入则使用传入值，未传则自动取当前 UTC 时间；已关闭后禁止修改标题 / 设备 / 优先级 / 负责人 | 409（修改已关闭工单） |
| **BR-02** | 状态 → `InProgress` | 必须有 `Assignee`，否则拒绝 | 400 |
| **BR-03** | `Priority = High` 且 `Status = Open` | 创建为 High + Open，或 Open 状态下升级为 High：`ApprovalRequired = true` 并生成一条 `Pending` 审批记录（已有 Pending 则不重复生成） | —（自动生效） |
| **BR-04（简化）** | `Closed` 改回 `Open/InProgress` | 仅 `Admin` 可重开，重开时清空 `ClosedAt` | 403（非 Admin） |
| 权限 | — | 分配/改状态仅 `Engineer` / `Admin`；关闭与审批仅 `Admin`；`Employee` 只能修改自己创建的工单 | 403 |
| 历史 | 创建 / 分配 / 状态变更 / 审批 / 更新字段 | 写入 `mnt_TicketHistory`（`Created` / `Assigned` / `StatusChanged` / `Closed` / `Commented`） | — |

`HistoryAction` 取值：`Created`、`Assigned`、`StatusChanged`、`Commented`、`Closed`；审批通过与驳回以 `Commented` 记录在历史里。

## 5. 最小 API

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
| PUT | `/api/tickets/{id}` | 更新标题 / 设备 / 优先级（BR-01 / BR-03） | 200 |
| POST | `/api/tickets/{id}/assign` | 分配负责人（`assigneeId`） | 200 |
| POST | `/api/tickets/{id}/status` | 状态流转（`status`、可选 `closedAt` / `note`） | 200 |
| POST | `/api/tickets/{id}/approvals` | 审批（`decision`：`Approved` / `Rejected`，可选 `approvalId` / `comment`） | 200 |

角色范围（演示近似，非 v2 的完整 Business Unit 模型）：

- `employee`：只看自己创建的工单（种子下 4 条：`#1/#3/#5/#7`）；
- `engineer`：看所有未闭环（`Open` + `InProgress`）工单（种子下 5 条）；
- `admin`：看全部（8 条）。

错误统一 ProblemDetails（`application/problem+json`，带 `code` 扩展：`validation` / `forbidden` / `notfound` / `conflict`）：
400 业务校验、401 缺少/未知演示身份、403 越权、404 不存在、409 规则冲突（关闭后修改、重复审批、同状态流转等）。

## 6. 运行与测试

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
curl -H "X-Demo-User: admin" $BASE/api/users

# 创建 High + Open（BR-03 自动生成 Pending 审批）
curl -X POST $BASE/api/tickets \
  -H "X-Demo-User: employee" -H "Content-Type: application/json" \
  -d '{"title":"冷却泵异响","device":"EQ-200","priority":"High"}'

# 分配 / 流转 / 审批（id 用上面的返回或 /api/tickets 列表里的 id）
curl -X POST $BASE/api/tickets/<ticketId>/assign \
  -H "X-Demo-User: engineer" -H "Content-Type: application/json" \
  -d '{"assigneeId":"<engineerGuid>"}'
curl -X POST $BASE/api/tickets/<ticketId>/status \
  -H "X-Demo-User: engineer" -H "Content-Type: application/json" -d '{"status":"InProgress"}'
curl -X POST $BASE/api/tickets/<ticketId>/status \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" -d '{"status":"Closed"}'
curl -X POST $BASE/api/tickets/<ticketId>/approvals \
  -H "X-Demo-User: admin" -H "Content-Type: application/json" -d '{"decision":"Approved","comment":"同意"}'
```

## 7. 测试与规则映射（31 个测试）

| 测试文件 | 数量 | 覆盖 |
| --- | --- | --- |
| `ModelTests` | 2 | 四张表名、两个 User→Ticket 外键与 Restrict/SetNull 删除行为、Ticket/Approval 的 Restrict；种子 3 用户 + 8 工单 + 3 待审批 + InProgress/Closed 约束 |
| `TicketServiceTests` | 23 | BR-01（ClosedAt 自动补/显式值、关闭后改字段与分配被拒、Engineer 不能关闭）、BR-02（无负责人进 InProgress 被拒、有负责人成功并写历史）、BR-03（创建 High 触发 Pending 审批、Medium 不触发、Open 升 High 触发）、分配与权限、审批通过与驳回/重复审批/非 Admin、简化 BR-04 重开、角色范围查询、越权查看被拒 |
| `ApiTests` | 6 | `/health`、缺失/未知 `X-Demo-User` 401、三种身份列表范围（8/4/5）、High 创建 → 审批通过端到端、创建→分配→InProgress→关闭全流程与历史、规则错误码 400/403/409 |

## 8. 本机冒烟记录（2026-12-16）

针对真实运行的 `http://localhost:18090`（临时 SQLite 文件）执行：

```text
HEALTH 200 {"status":"Healthy","service":"DataversePrototype"}
SCOPE admin=8 employee=4 engineer=5
CREATE=201 NUMBER=9 APPROVAL_REQUIRED=True DECISION=Pending
ASSIGN=200 ASSIGNEE_NO=engineer
INPROGRESS=200 STATUS=InProgress
APPROVE=200 DECISION=Approved
CLOSE=200 STATUS=Closed CLOSEDAT=2026-12-16T03:51:36.6477462
ERR_EMPLOYEE_ASSIGN=403
ERR_BR02=400 DETAIL=BR-02：InProgress 状态必须有负责人
ERR_BR01=409 DETAIL=BR-01：已关闭工单不允许修改标题、设备或优先级
ERR_NO_HEADER=401
HISTORY=6 ACTIONS=Commented,Created,Assigned,StatusChanged,Commented,Closed
```

> 说明：`HISTORY` 中同一毫秒的 Created/Commented 排序受排序稳定性影响；服务层已把 BR-03 触发审批历史的 `ChangedAt` 设为创建时间 +1ms，保证 Created 在前。

## 9. 与云端 Dataverse 的差异 / 已知限制

- **认证**：`X-Demo-User` 只是本地演示角色头，没有 JWT、Entra ID、签名或防伪造；云端应使用 Entra ID + 安全角色。
- **规则载体**：规则写在应用服务层；云端应优先用 Dataverse Business Rule / 计算列 / 插件 / Power Automate，并按需配合安全角色。
- **删除行为**：SQLite 用 `Restrict` / `SetNull` 近似 Dataverse 的 Restrict / Remove Link；`Cascade` 未使用（保护审计轨迹）。
- **角色范围**：简化成「Employee 自己的 / Engineer 未闭环 / Admin 全部」，没有 `mnt_Department` 的 Business Unit 层级，也没有记录共享。
- **表结构治理**：`EnsureCreated` 建库而非迁移；云端由解决方案（Unmanaged/Managed）+ 发布管线管理。
- **审计**：原型没有 Dataverse 的 Audit History / 列级审计开关；历史表只记录业务动作。
- **并发与事务**：未做乐观并发（RowVersion）；服务内多次 SaveChanges 未包显式事务。
- **下一步（Week 15）**：补完整角色/部门范围、审批与关闭的约束联动（例如未通过审批的 High 工单是否禁止关闭）、迁移脚本与更多 API 端到端测试；真实云端 Dataverse 落地仍「待租户」。

## 10. 关联

- Dataverse 四表模型 v2 设计：[powerplatform-data-model.md](powerplatform-data-model.md)
- PAD 日报与 Excel 流：[powerplatform-data-model.md](powerplatform-data-model.md) 第 2–3 节、[pad-excel-flow.md](pad-excel-flow.md)
- Power Platform 全景与 ALM：[powerplatform-fundamentals.md](powerplatform-fundamentals.md)
