# OpsDesk 本地核心 v2.9（.NET 10 + EF Core SQLite + React Web 前端，多角色丰富演示档）

> 边界：无 M365/Entra 租户，不创建云端 Dataverse 环境；OpsDesk 核心由本地 Dataverse 原型升级而来
> （Week20 统一改名为 `src/OpsDesk.Api` + `tests/OpsDesk.Tests`，数据库文件 `opsdesk.db`），把
> [powerplatform-data-model.md](powerplatform-data-model.md) 的四表 v2 模型落到本地 .NET 10 + EF Core SQLite。
> v2.1 补充了**部门/BU 记录范围、字段级权限、审批↔关闭联动、High 降级取消审批**；
> v2.2 补充了**重开 High 必须重新审批、EF Core 迁移、乐观并发（Version）、TicketNumber 并发重试、关闭校验 409 子错误码、PAD 对账进入 dotnet test/CI**；
> v2.3（Week17）补充了**最小审批工作台 `/demo.html`、一键演示脚本、`/api/users` 范围收窄（P1）与三张工作台截图**；
> v2.4（Week19 / OpsDesk）补充了**真实 JWT/PBKDF2 登录（EmployeeNo 作登录名）、移除 `X-Demo-User`、工作台登录框（sessionStorage + Bearer）**；
> v2.5（Week20 / OpsDesk 产品化）补充了**项目/品牌统一改名 `OpsDesk.Api` + `OpsDesk.Tests`、工作台仪表概览/角色说明/导出按钮、OpenAPI/Scalar（Bearer 安全方案）与 CSV 导出接口 `GET /api/exports/tickets.csv`**；
> v2.6（Week21/Week22 / 运维与安全加固）补充了 **PAD 实时导出脚本与校验（Week21，见 [opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)）、`Seed:DemoUsers` 与 `OpenApi:Enabled` 安全开关（Production 默认关闭）、登录按 IP 限流（5 次/分钟，429 `rate_limited`）、事务边界审计结论（单次 SaveChanges 隐式事务）与 OpsDesk 容器化（`Dockerfile.opsdesk` + `docker-compose.opsdesk.yml`，见 [opsdesk-ops.md](opsdesk-ops.md)）**。
> v2.7（Week23 / 新版 Web 前端）补充了 **`apps/opsdesk-web`（React 19 + TypeScript + Vite 8 + Fluent UI 9）构建产物由 API 同源托管在 `/app/`（hash 路由、`/app` → `/app/` 精确重定向、保留 `/demo.html` 保底），见 [opsdesk-web.md](opsdesk-web.md)**。
> v2.8（Week24 / 作品化收口）补充了 **`run-local-demo.ps1` 升级为 6 步（STEP 1/6 自动构建前端并校验 `/app/` 200，修复干净克隆体验）；新增架构文档、ADR 0002–0004、演示脚本与视频、面试指南与简历 bullet**（[architecture.md](architecture.md)、[ADR](adr/0001-core-backend.md)、[opsdesk-demo-script.md](opsdesk-demo-script.md)、[interview-guide.md](interview-guide.md)）。
> v2.9（Week24 补充 / 多角色丰富演示档）补充了 **演示账号扩至 8 个（2 Admin / 3 Engineer / 3 Employee，覆盖 Facility / Production / Logistics）、新增 `Seed:DemoProfile=rich` 追加 `#9–#24` 共 24 条跨部门工单、登录限流改为 `Auth:LoginRateLimit:PermitLimit` 可配置（默认仍 5 次/分钟，本地演示脚本设 100）、`/app/` 登录页 8 账号一键填入、`scripts/verify-rich-demo.ps1` 与 `RichDemoSeedTests`**；base 8 条基线不变（PAD/视频/截图仍以 base 为准）。
> **不是生产实现，也不是云端 Dataverse 替代品。**

## 1. 设计摘要

- 项目位置：`src/OpsDesk.Api`（Minimal API，端口 18090）+ `tests/OpsDesk.Tests`（xUnit）。
- 数据库：SQLite 本地文件 `opsdesk.db`（`.gitignore` 已忽略 `*.db`）。
- 建库方式（v2.2）：**EF Core 迁移**——启动时 `Database.Migrate()` + 幂等种子，不再使用 `EnsureCreated`；迁移文件在 `src/OpsDesk.Api/Data/Migrations/` 入库（`InitialCreate` + `AddUserPasswordHash` + ModelSnapshot）。
- 四张表：`mnt_User`、`mnt_Ticket`、`mnt_TicketHistory`、`mnt_Approval`，表名与列名统一 `mnt_` 前缀。
- 实体：`MntUser` / `MntTicket` / `MntTicketHistory` / `MntApproval`，主键 `Guid`，枚举按字符串存储（英文内部值）；`MntUser` 新增 `mnt_PasswordHash`（PBKDF2 哈希，不返回给前端 DTO）。
- 认证（v2.4）：`POST /api/auth/login`（`username` 即 `EmployeeNo` + 密码）返回 Bearer JWT；所有 `/api/*`（除登录）要求 `Authorization: Bearer <token>`；从 JWT claims 取 `MntUser.Id` 作为服务层 `actorId`；**`X-Demo-User` 演示头已移除**。`/health`、`/demo.html`、`/app/`（静态壳）与 `/` 匿名。
- 规则：BR-01 / BR-02 / BR-03 + 字段级权限 + 审批生命周期（Pending / Approved / Rejected / Cancelled）+ BR-04（仅 Admin 可重开；重开 High 必须重新审批）。
- 并发（v2.2）：`mnt_Ticket.mnt_Version` 乐观并发版本号（每次写操作 +1，EF 以原始版本作为 UPDATE 条件）；`TicketNumber = Max+1` 撞唯一索引或 SQLite 写锁时清理跟踪并重试。
- 工作台（v2.3/v2.4/v2.5）：`src/OpsDesk.Api/wwwroot/demo.html` 原生静态页（不引框架），带登录框；JWT 存 `sessionStorage`，请求自动带 Bearer；由 `UseStaticFiles` 提供，`/` 重定向到 `/demo.html`；v2.5 增加仪表概览、角色说明与 Admin「导出 CSV」按钮。
- 新版 Web 前端（v2.7，Week23）：`apps/opsdesk-web`（React 19 + TypeScript + Vite 8.4.2 + Fluent UI 9，`base=/app/`）；开发时 Vite 5174 将 `/api`、`/health` 代理到 `http://127.0.0.1:18090`；`npm run build` 输出到 `src/OpsDesk.Api/wwwroot/app`（gitignore），API 同源托管 `/app/`；hash 路由 `#/login`、`#/dashboard`、`#/tickets`、`#/tickets/:id`、`#/approvals`、`#/reports`；`/app` 精确路径 302 到 `/app/`（避免 `MapGet("/app")` 同时匹配 `/app/` 的重定向循环）；`/demo.html` 保留保底。详见 [opsdesk-web.md](opsdesk-web.md)。
- OpenAPI / Scalar（v2.5，v2.6 加开关）：`AddOpenApi` + `MapOpenApi`（`/openapi/v1.json`）与 `MapScalarApiReference`（`/scalar/v1`），文档声明 `Bearer`（HTTP bearer / JWT）安全方案；**v2.6 起由 `OpenApi:Enabled`（env `OpenApi__Enabled`）控制，Development 默认开启、Production 默认关闭**，仅显式 `true` 时映射；`/api/*` 仍要求 Bearer。
- 安全开关与限流（v2.6/v2.9）：`Seed:DemoUsers`（env `Seed__DemoUsers`）控制是否写入演示账号/基线种子（Development 默认 true，Production 默认 false）；`Seed:DemoProfile`（env `Seed__DemoProfile`，默认 `base`，可选 `rich`）控制是否追加 `#9–#24` 共 16 条跨部门工单；`POST /api/auth/login` 按 IP 固定窗口限流（默认 5 次/分钟，可用 `Auth:LoginRateLimit:PermitLimit` 覆盖；超限 429 ProblemDetails `code=rate_limited` + `Retry-After`）；`scripts/run-local-demo.ps1` 与 `start-opsdesk.ps1` 显式开启本地演示开关并把限流调到 100（仅本地演示，便于快速切换 8 个演示账号）；详见 [opsdesk-ops.md](opsdesk-ops.md)。
- CSV 导出（v2.5）：`GET /api/exports/tickets.csv`（仅 Admin；`status`/`priority`/`department` 过滤；固定 10 列表头 + UTF-8 BOM + `Content-Disposition` 附件名），字段 ↔ KPI/PAD 映射见 [business-analysis.md](business-analysis.md) §6.1。
- 一键演示（v2.3/v2.4/v2.9）：`scripts/run-local-demo.ps1`（自动生成临时 JWT 密钥，登录后完成 PAD 对账；`-RichDemo` 切换丰富演示档并运行 `scripts/verify-rich-demo.ps1` 输出 `MULTI_ROLE: PASS`）。

## 2. 表与关系

| 实体 | 表 | 关键列 |
| --- | --- | --- |
| `MntUser` | `mnt_User` | `mnt_Id`、`mnt_EmployeeNo`（唯一，兼登录名）、`mnt_Name`、`mnt_Email`、`mnt_Role`、`mnt_Department`、`mnt_PasswordHash`（v2.4 PBKDF2 哈希） |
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

- **8 个多角色/多部门演示账号**（`mnt_EmployeeNo` 兼 JWT 登录名；口令由 PBKDF2 哈希保存，开发口令见 README，仅本地演示）：
  - 管理员：`admin`（王敏，Admin，**Facility**，`Admin#123`）、`admin2`（赵磊，Admin，**Production**，`Admin2#123`）
  - 工程师：`engineer`（李强，Engineer，**Facility**，`Engineer#123`）、`engineer2`（陈静，Engineer，**Production**，`Engineer2#123`）、`engineer3`（刘洋，Engineer，**Logistics**，`Engineer3#123`）
  - 员工：`employee`（张伟，Employee，**Production**，`Employee#123`）、`employee2`（孙丽，Employee，**Logistics**，`Employee2#123`）、`employee3`（周杰，Employee，**Facility**，`Employee3#123`）
  - 同一组账号同时存在于 base 与 rich 两档；`EnsureDemoUsers` 按 `EmployeeNo` 幂等补齐（旧本地库升级后会补上新增账号）。
- **基础档（默认 `Seed__DemoProfile=base`）：8 条工单**与 `samples/powerplatform/tickets.csv` 对齐（编号 1–8，标题/设备/状态/优先级/时间一致）；报修人沿用原 3 个账号，便于演示部门范围，并作为 PAD 对账/E2E/演示视频/截图的稳定基线：
  - `#1`、`#5`、`#7`：employee 报修（Production）、High + Open → `ApprovalRequired = true`，各生成 1 条 `Pending` 审批（审批人 `admin`）；
  - `#2`、`#6`：engineer 报修（Facility）、InProgress，负责人 `engineer`；
  - `#3`：employee 报修、Closed（High，不触发审批）；
  - `#4`、`#8`：admin 报修（Facility）、Closed（Low）；
  - 同步写入 `Created` / `Assigned` / `StatusChanged` / `Closed` 历史记录；
  - v2.1：`mnt_Ticket.mnt_Department` 在创建时取报修人部门（Production / Facility），后续报修人部门变化不影响已有工单的归属范围。
- **丰富演示档（`Seed__DemoProfile=rich`）：在 8 条基线上追加 `#9–#24` 共 16 条**，合计 **24 条**跨部门工单：
  - 状态：Open 10 / InProgress 6 / Closed 8；优先级：High 12 / Medium 7 / Low 5；部门：Facility 9（`#2/#4/#6/#8/#9–#13`）/ Production 10（`#1/#3/#5/#7/#14–#19`）/ Logistics 5（`#20–#24`）；
  - 报修人：employee3 负责 Facility `#9–#13`，employee 负责 Production `#14–#19`，employee2 负责 Logistics `#20–#24`；负责人分别匹配 `engineer` / `engineer2` / `engineer3`，审批人分别匹配 `admin` / `admin2`；
  - 审批：Pending 共 6（base `#1/#5/#7` + rich `#9/#14/#16`）、Approved 4（`#10/#13/#18/#23`）、Rejected 1（`#20`，可演示重新发起审批）；High 工单均 `ApprovalRequired=true` 且带审批记录；非 High 无审批；
  - 角色范围示例（rich）：`admin/admin2` 24 条；`engineer` 5 条（`2,6,9,10,11`）；`engineer2` 7 条（`1,5,7,14,15,16,17`）；`engineer3` 4 条（`20,21,22,24`）；`employee` 10 条；`employee2` 5 条（`20–24`）；`employee3` 5 条（`9–13`）；
  - 历史/审批时间线完整写入（创建、分配、InProgress、审批通过/驳回、关闭），满足 BR-01/BR-02；`SeedRichDemo` 幂等（已有 `TicketNumber > 8` 时直接返回）。

## 4. 业务规则与服务层（v2.2 / v2.3 / v2.4）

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
| **用户列表范围（v2.3 P1）** | `GET /api/users` | 按 JWT 身份收窄：`Employee` 只看自己；`Engineer` 看本部门（种子 Facility = engineer/admin）；`Admin` 看全部 | 200 |
| **真实登录（v2.4）** | `POST /api/auth/login` + 受保护 `/api/*` | `EmployeeNo` + 密码（PBKDF2 校验，失败也做等价哈希避免账号枚举）→ Bearer JWT（sub/NameIdentifier=Guid、Name=EmployeeNo、Role、department；有效期 60 分钟）；无/错误/过期 token → 401 ProblemDetails（`unauthorized`，带 `WWW-Authenticate: Bearer`）；登录失败统一 401 `invalid_credentials`；缺失参数 400 `validation`；`X-Demo-User` 不再被接受 | 200 / 400 / 401 / 403 |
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
| `invalid_credentials` | 登录用户名或密码错误（401，不暴露账号是否存在） |
| `unauthorized` / `forbidden` | 缺少/无效/过期 Bearer Token（401）；JWT 授权拒绝（403） |

## 5. 角色范围与字段权限（列表 / 详情 / 历史 / 审批 / 写操作一致）

| 身份 | 可见/可操作范围 | 写权限 |
| --- | --- | --- |
| `employee` | 仅自己创建的工单（种子 4 条：`#1/#3/#5/#7`）；他人详情 / 历史 / 审批均 403；`/api/users` 只有自己 | 创建（只能为自己）；修改自己**未关闭**工单的 `Title` / `Device`；不能改 `Priority`，不能分配 / 改状态 / 关闭 / 审批 |
| `engineer` | **本部门**（按工单 `mnt_Department`，创建时取报修人部门）且状态为 `Open` / `InProgress` 的工单（种子 2 条：`#2/#6`）；跨部门或已关闭的详情 / 历史 / 审批均 403；`/api/users` 为本部门用户（admin、engineer） | 仅在本范围内：分配、更新标题/设备/优先级（非降级 High）、改状态；不能关闭 / 审批 / 重开 / 降级 High |
| `admin` | 全部（8 条）；`/api/users` 全部 3 个用户 | 全部；包含关闭、审批、重发审批、降级取消审批、重开 |

> 范围校验统一通过 `CanView` / `ApplyScope` 实现：列表、详情、历史、审批查询与 `Update` / `Assign` / `ChangeStatus` 写操作使用同一判定。
> 优先级：对 Engineer 而言，范围之外（跨部门或 Closed）先返回 403；范围内的 Closed 修改由 Admin 触发 BR-01 409。

## 6. 最小 API

所有 `/api/*`（除 `/api/auth/login`）都需要 `Authorization: Bearer <JWT>`（缺失/无效/过期返回 401 ProblemDetails + `WWW-Authenticate: Bearer`）；`/health`、`/api/auth/login`、`/demo.html`（及 `/` 重定向）匿名开放。
JWT 从 `POST /api/auth/login` 获取；`TicketDto` 末尾返回 `version`；更新/分配/状态/审批/重发请求可带可选 `version` 做快速失败（不传时仍由 EF 并发令牌兜底）。

| 方法 | 路径 | 说明 | 主要成功码 |
| --- | --- | --- | --- |
| GET | `/health` | 存活检查（匿名） | 200 |
| GET | `/` | 重定向到 `/demo.html`（审批工作台） | 302 |
| GET | `/demo.html` | 原生静态工作台页面（登录框 + 无框架） | 200 |
| GET | `/openapi/v1.json` | OpenAPI 文档（匿名；`OpsDesk API` + `Bearer` securityScheme/securityRequirement） | 200 |
| GET | `/scalar/v1` | Scalar API 参考 UI（匿名；本地/演示用，输入 Bearer Token 调试） | 200 |
| GET | `/api/exports/tickets.csv` | CSV 导出（**仅 Admin**）：可选 `status` / `priority` / `department` 过滤；固定 10 列；UTF-8 BOM；`Content-Disposition: attachment; filename="opsdesk-tickets-<yyyyMMdd>.csv"` | 200 / 401 / 403 |
| POST | `/api/auth/login` | 登录（匿名）：`{ "username": "admin", "password": "..." }` → JWT + 用户信息 | 200 |
| GET | `/api/users` | 按 JWT 身份范围列出用户（Employee 自己 / Engineer 本部门 / Admin 全部） | 200 |
| GET | `/api/tickets?status=&priority=` | 按 JWT 身份范围查询工单，可按状态/优先级筛选 | 200 |
| GET | `/api/tickets/{id}` | 工单详情（含历史、审批与 `version`） | 200 |
| GET | `/api/tickets/{id}/history` | 工单历史 | 200 |
| GET | `/api/tickets/{id}/approvals` | 工单审批记录 | 200 |
| POST | `/api/tickets` | 创建工单（`title`、`device`、`priority`、可选 `requesterId`）；编号冲突自动重试 | 201 |
| PUT | `/api/tickets/{id}` | 更新标题 / 设备 / 优先级（BR-01 / BR-03 / 降级取消审批 / 字段权限 / 并发） | 200 |
| POST | `/api/tickets/{id}/assign` | 分配负责人（`assigneeId`，可选 `version`） | 200 |
| POST | `/api/tickets/{id}/status` | 状态流转（`status`、可选 `closedAt` / `note` / `version`；High 关闭校验审批，重开 High 重新审批） | 200 |
| POST | `/api/tickets/{id}/approvals` | 审批（`decision`：`Approved` / `Rejected`，可选 `approvalId` / `comment` / `version`） | 200 |
| POST | `/api/tickets/{id}/approvals/resubmit` | Admin 对 `Rejected` 审批重新发起（生成新的 `Pending`，可选 `version`） | 200 |

错误统一 ProblemDetails（`application/problem+json`，带 `code` 扩展：`validation` / `unauthorized` / `invalid_credentials` / `forbidden` / `notfound` / `conflict` 或细分码 `approval_pending` / `approval_rejected` / `approval_missing` / `concurrency_conflict` / `ticket_number_conflict`）：
400 业务校验、401 缺少/无效/过期 Bearer Token 或登录失败、403 越权、404 不存在、409 规则冲突（审批未通过关闭、关闭后修改、重复审批、并发冲突、编号冲突、同状态流转等）。

### 6.1 CSV 导出契约（v2.5，Week21 PAD 直接读取）

`GET /api/exports/tickets.csv` 返回 `text/csv; charset=utf-8`（带 UTF-8 BOM，兼容 Excel/PAD 中文），按 `ticketNumber` 升序：

```text
ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired
```

- 前 8 列与 PAD 输入格式（`high-priority-open-2026-12-13.csv`）同名兼容；追加 `department`、`approvalRequired` 支持部门与审批 KPI；字段 ↔ KPI / PAD 映射详见 [business-analysis.md](business-analysis.md) §6.1。
- `createdAt`/`closedAt` 为 ISO 8601 UTC（`yyyy-MM-ddTHH:mm:ssZ`）；未关闭时 `closedAt`/`closedBy` 为空串；`closedBy` 取最近一次 `Closed` 历史的操作人 `EmployeeNo`（重开后再关闭取最新一次）。
- 过滤参数：`status=Open|InProgress|Closed`、`priority=High|Medium|Low`、`department=Production|Facility`（空则全量）；EF 参数化查询。
- 权限：仅 `Admin`；`Employee`/`Engineer` → 403 `forbidden`；无 token → 401 `unauthorized` + `WWW-Authenticate: Bearer`。
- 响应头：`Content-Disposition: attachment; filename="opsdesk-tickets-<yyyyMMdd>.csv"`（日期取 UTC）。

## 7. 审批工作台 `/demo.html`（v2.3/v2.4/v2.5 OpsDesk 产品化）

`src/OpsDesk.Api/wwwroot/demo.html` 是单文件原生静态页（纯 HTML/CSS/JS，无第三方框架/CDN，随 Web SDK 内容根 `wwwroot` 提供）：

- **登录框**：用户名（EmployeeNo）+ 密码 → `POST /api/auth/login`；成功后 JWT 存 `sessionStorage`（`opsdesk_token` / `opsdesk_user`），所有 `fetch` 自动带 `Authorization: Bearer <token>`；退出登录清空 sessionStorage；登录失败显示 `401 invalid_credentials 用户名或密码错误`；token 过期（401）自动清会话回到登录页并提示“登录已过期，请重新登录”。
- **仪表概览（v2.5）**：顶部 4 张卡片——High + 未闭环（含编号，如 `#1 #5 #7`）、需审批（未闭环，种子 3）、当前身份可见工单（admin 8 / employee 4 / engineer 2）、我的范围（角色 + 部门）。
- **High + 未闭环**：左侧固定展示 `priority=High` 且 `status != Closed` 的工单编号 chips（admin 登录后为 `#1 #5 #7`），下方展示当前身份可见的全部工单（Employee 仅见自己 4 条、Engineer 本部门 2 条）。
- **工单详情**：设备、部门、报修人、负责人、优先级、状态、是否需审批、`Version`、`ClosedAt`，以及审批记录表与历史记录表。
- **操作按钮**：审批通过 / 审批驳回 / 重新发起审批 / 关闭工单 / 重开工单（带可选审批意见；仅 Admin 可操作，其他人按钮禁用；请求携带当前 `Version`）；按钮下方按角色显示操作说明（说明为何禁用）。
- **导出 CSV（v2.5）**：Admin 在列表右上角可见「导出 CSV」按钮，携带 Bearer 调用 `GET /api/exports/tickets.csv` 并下载 `opsdesk-tickets.csv`；其他角色不显示按钮。
- **409 子错误码可见**：结果区显示如 `409 approval_pending 审批未通过（Pending）的 High 工单不能关闭，请先完成审批`；成功显示 `HTTP 200 关闭工单成功：工单 #1 状态 Closed`。页面兼容 ProblemDetails 顶层 `code` 与 `extensions.code`。
- 左侧附「演示提示」5 步操作指引，便于现场演示；页面不再发送 `X-Demo-User`；所有动态文本用转义/`textContent` 输出，不拼接未转义 HTML。
- 新截图（Week20）：`docs/images/opsdesk-admin-dashboard.png`（admin 仪表+列表+详情）、`opsdesk-approval-409.png`（409 approval_pending）、`opsdesk-employee-view.png`（employee 4 条、按钮禁用、无导出按钮）。

实测截图（Playwright + 本机 Edge，登录 admin 后截取；`-KeepRunning` 启动的原型）：

| 截图 | 说明 |
| --- | --- |
| ![admin 列表](images/demo-workbench-admin.png) | admin 视角：High + 未闭环 `#1 #5 #7`，选中 `#1`（Pending 审批） |
| ![409 approval_pending](images/demo-workbench-409-approval-pending.png) | 直接关闭 `#1` → 红色结果区显示 `409 approval_pending` |
| ![关闭成功](images/demo-workbench-closed.png) | 审批通过后再关闭 → `HTTP 200 关闭工单成功`，状态 `Closed` |

## 8. 一键演示脚本 `scripts/run-local-demo.ps1`（v2.3/v2.4/Week21；Week24 起 6 步）

一条命令完成 6 步：**自动构建新版前端（`apps\opsdesk-web`；缺 `node_modules` 时先 `npm ci`）** → 构建核心 → 用全新空 SQLite 库启动 API（`Database.Migrate()` + 幂等种子，自动生成仅本次进程使用的随机 `Jwt__SigningKey`）→ `/health` + 检查 `/demo.html` 与 `/app/` 均 HTTP 200（`/app/` 含 `<div id="root">`）→ 以 admin 登录 JWT 后运行 PAD ↔ API 对账脚本并断言 `1,5,7` PASS → **admin 登录导出 `exports\opsdesk-tickets.csv`（`rows=8, cols=10, bom=true`）** → 打印 `WEB_APP` / `WORKBENCH` 与 PAD 下一步提示；默认导出后停止 API（PAD 只读文件），`-KeepRunning` 保留：

```powershell
# 默认：演示完成后自动停止 API 进程（退出码 0=成功，1=失败）
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1

# 保留 API 继续运行（用于手工打开新版前端/截图），脚本会打印 PID 与停止命令
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning

# 可选参数：端口 / 构建配置 / 跳过前端构建（无 Node 环境时走 /demo.html 保底）
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -Port 18090 -Configuration Release
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning -SkipWebBuild
```

实测输出（Week24 默认模式，退出码 0；含 STEP 1/6 前端构建与 STEP 4/6 `/app/` 校验；PAD 两条流随后在桌面控制台手动运行）：

```text
STEP 1/6: building new web frontend (apps\opsdesk-web) ...
> opsdesk-web@0.1.0 build
> tsc -b && vite build
✓ 2159 modules transformed.
✓ built in 667ms
STEP 2/6: building OpsDesk.Api ...
STEP 3/6: starting API on a fresh empty database (EF Core Migrate + seed) ...
HEALTH: http://127.0.0.1:18090/health -> Healthy
DB: C:\Users\LENOVO~1\AppData\Local\Temp\opsdesk-demo-489098e10e8d4b278ff6c6a0d579bd2a.db
STEP 4/6: checking /demo.html and /app/ ...
PAGE: http://127.0.0.1:18090/demo.html -> HTTP 200
APP: http://127.0.0.1:18090/app/ -> HTTP 200 (root div)
STEP 5/6: PAD <-> API reconciliation via /api/auth/login JWT (expected 1,5,7) ...
PASS: PAD CSV and API High+unclosed match expected 1,5,7
RECONCILE: PASS
STEP 6/6: exporting live tickets via JWT (/api/exports/tickets.csv) ...
EXPORT: D:\work\dotnet-m365-learning\exports\opsdesk-tickets.csv (rows=8, cols=10, bytes=823, bom=true)
HEADER: ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired
EXPORT_OK
EXPORT: PASS
PAD_NEXT: run TicketDailyReport and HighPriorityOpenTickets_Live in Power Automate Desktop (they read ...\exports\opsdesk-tickets.csv), then run: powershell -ExecutionPolicy Bypass -File scripts\verify-pad-live.ps1
NOTE: PAD desktop flows are manual GUI steps; this script never triggers PAD. Data is deterministic only on a fresh DB/seed.
WEB_APP: http://127.0.0.1:18090/app/
WORKBENCH: http://127.0.0.1:18090/demo.html
CLEANUP: API process stopped (PID=17520)
```

`-KeepRunning` 模式实测：脚本退出后 `GET /health` 仍返回 `Healthy`，并打印 `KEEP: API still running (PID=...)`。`-SkipWebBuild` 跳过前端构建并提示 `/app/` 可能不可用、`/demo.html` 仍可用。

> 脚本以项目目录作为工作目录启动构建产物，确保 ASP.NET Core 内容根能解析 `wwwroot\demo.html`；每次使用新的临时空库，天然验证 EF Core 迁移。随机 JWT 密钥只存在于子进程环境变量，不落仓库、不写入输出。

## 9. PAD ↔ API 对账（脚本 + CI 测试）

`scripts/verify-pad-high-open.ps1` 读取 PAD Excel 流输出的 CSV（默认 `high-priority-open-2026-12-13.csv`，取 `ticketId` 列），
调用本地 API `GET /api/tickets?priority=High` 并过滤 `status != Closed`，比对两边集合且期望为 `#1/#5/#7`：

```powershell
# 先启动核心 API（18090，需配置 Jwt__SigningKey）或直接运行 run-local-demo.ps1 -KeepRunning
# 脚本默认以 admin / Admin#123 调用 POST /api/auth/login 换取 JWT，再用 Authorization: Bearer 查询
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-high-open.ps1
# 可选：-Username / -Password / -ApiBase / -Expected
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-high-open.ps1 -Username admin -Password 'Admin#123' -Expected '1,5,7'
```

匹配失败或登录/API 无法访问时退出码为 1，并输出 `FAIL:` 原因（登录失败提示 login/token 失败）。

**对账进入 `dotnet test` / CI**——`tests/OpsDesk.Tests/PadCsvConsistencyTests.cs` 直接从仓库根读取同一份 CSV，
通过 `WebApplicationFactory` 调 API（admin 身份 `GET /api/tickets?priority=High` 过滤未闭环），断言 CSV 与 API 两边均为 `[1,5,7]`，
随 `dotnet test` 自动执行，无需手工启动 API。

**Week21 实时闭环**——`scripts/export-opsdesk-tickets.ps1`（admin JWT → `exports\opsdesk-tickets.csv`，10 列/8 行，校验表头/行数，不落密钥）与 `scripts/verify-pad-live.ps1`（校验导出 10 列/8 行、日报 6/2/2/2/3/5 + 6 行明细、高优先级 10 列/3 行 1,5,7、归档 `archive\opsdesk-tickets-2026-12-13.csv`，输出 `PAD_LIVE: PASS`）；PAD 两条流（`TicketDailyReport`、`HighPriorityOpenTickets_Live`）在 Power Automate Desktop 手动运行，详见 [opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)。

## 10. 5 步演示脚本（Week20/21 OpsDesk 产品化 + PAD 实时闭环）

前置：执行 `powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning`，记下输出的 `WEB_APP` 与 `WORKBENCH` 地址（默认 `http://127.0.0.1:18090/app/` 与 `http://127.0.0.1:18090/demo.html`）；脚本同时导出 `exports\opsdesk-tickets.csv`（8 行/10 列）供 PAD 读取。

1. **启动、自检与导出**：脚本完成新版前端构建、迁移启动、健康检查、工作台与 `/app/` 200、以 admin 登录 JWT 后 PAD↔API 对账 PASS（`1,5,7`）、STEP 6/6 实时导出（`EXPORT: PASS`），并打印地址与 PAD 下一步；`-KeepRunning` 保留 API。
2. **admin 登录与列表**：打开工作台，在登录框输入 `admin / Admin#123`；登录后顶部仪表显示 High + 未闭环 3（`#1 #5 #7`）、需审批 3、可见工单 8，左侧 chips 为 `#1 #5 #7`，自动选中 `#1`，右上显示 `admin（王敏 · Admin · Facility）`。截图：[opsdesk-admin-dashboard.png](images/opsdesk-admin-dashboard.png)。
3. **直接关闭被拦截**：保持 `#1`，点「关闭工单」→ 红色结果区显示 `409 approval_pending`（审批未通过（Pending）的 High 工单不能关闭）。截图：[opsdesk-approval-409.png](images/opsdesk-approval-409.png)。
4. **审批通过后关闭**：点「审批通过」，再点「关闭工单」→ 绿色 `HTTP 200 关闭工单成功：工单 #1 状态 Closed`，`ClosedAt` 有值，`#1` 从 High + 未闭环列表消失（剩 `#5 #7`）。
5. **重开与角色范围**：点「重开工单」→ 工单回到 `Open`、自动新建 `Pending` 审批（再次关闭会 409）；点「退出登录」后用 `employee / Employee#123` 登录，仅见自己 4 条、操作按钮禁用并显示原因、无导出按钮（截图 [opsdesk-employee-view.png](images/opsdesk-employee-view.png)）；Admin 可点「导出 CSV」下载当前导出。可选：对 High 工单先「审批驳回」→ 关闭得到 409 `approval_rejected` → 点「重新发起审批」生成新 `Pending`。

**PAD 实时闭环（Week21，第 6 步，可单独演示）**：`run-local-demo.ps1` 默认模式（全新 DB）导出后停 API → 在 Power Automate Desktop 手动运行 `TicketDailyReport` 与 `HighPriorityOpenTickets_Live`（均读 `exports\opsdesk-tickets.csv`）→ 运行 `powershell -ExecutionPolicy Bypass -File scripts/verify-pad-live.ps1` → `PAD_LIVE: PASS`；完整步骤与限制见 [opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)。

## 11. 运行与测试

```powershell
# 方式一：一键演示（推荐，见第 8 节；脚本自动生成临时 Jwt__SigningKey）
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1

# 方式二：手动运行（默认 http://localhost:18090，数据库 opsdesk.db）
# JWT 签名密钥走 User Secrets 或环境变量（>=32 字符，不提交仓库）：
dotnet user-secrets init --project src/OpsDesk.Api
dotnet user-secrets set "Jwt:SigningKey" "<请替换为随机长密钥>" --project src/OpsDesk.Api
# 或：$env:Jwt__SigningKey = "<随机长密钥>"
# 启动时执行 Database.Migrate() 建库/升级 + 幂等种子
dotnet run --project src/OpsDesk.Api --launch-profile http

# 跑测试（每个测试用临时 SQLite 文件执行 Migrate；API 测试用 WebApplicationFactory 临时库 + 测试专用 JWT 密钥）
dotnet test tests/OpsDesk.Tests -c Release

# 新增迁移（改动实体/关系后）
dotnet ef migrations add <Name> --project src/OpsDesk.Api --output-dir Data/Migrations
```

curl 示例（bash；先登录拿 JWT，再带 `Authorization: Bearer`）：

```bash
BASE=http://localhost:18090

# 登录（username = EmployeeNo）；从响应取 accessToken
curl -s -X POST $BASE/api/auth/login -H "Content-Type: application/json" \
  -d '{"username":"admin","password":"Admin#123"}'
ADMIN_TOKEN=<accessToken>
EMP_TOKEN=<employee accessToken>
ENG_TOKEN=<engineer accessToken>

curl $BASE/health
curl -H "Authorization: Bearer $ADMIN_TOKEN" $BASE/api/tickets
curl -H "Authorization: Bearer $ENG_TOKEN" $BASE/api/tickets     # 仅本部门 Open/InProgress
curl -H "Authorization: Bearer $EMP_TOKEN" $BASE/api/users       # 仅自己
curl -H "Authorization: Bearer $ENG_TOKEN" $BASE/api/users       # 本部门用户（admin、engineer）
curl -H "Authorization: Bearer $ADMIN_TOKEN" $BASE/api/users     # 全部 3 个用户

# 无 token / 仅 X-Demo-User → 401（演示头已移除）
curl -i -H "X-Demo-User: admin" $BASE/api/tickets

# 创建 High + Open（BR-03 自动生成 Pending 审批）
curl -X POST $BASE/api/tickets \
  -H "Authorization: Bearer $EMP_TOKEN" -H "Content-Type: application/json" \
  -d '{"title":"冷却泵异响","device":"EQ-200","priority":"High"}'

# 审批前关闭 High → 409 approval_pending；审批通过后可关闭
curl -X POST $BASE/api/tickets/<ticketId>/approvals \
  -H "Authorization: Bearer $ADMIN_TOKEN" -H "Content-Type: application/json" \
  -d '{"decision":"Approved","comment":"同意"}'
curl -X POST $BASE/api/tickets/<ticketId>/status \
  -H "Authorization: Bearer $ADMIN_TOKEN" -H "Content-Type: application/json" -d '{"status":"Closed"}'

# v2.2 乐观并发：带过期 version 更新 → 409 concurrency_conflict
curl -X PUT $BASE/api/tickets/<ticketId> \
  -H "Authorization: Bearer $ADMIN_TOKEN" -H "Content-Type: application/json" \
  -d '{"title":"并发测试","version":1}'

# v2.2 Admin 重开 High → 自动新建 Pending，再次关闭 409 approval_pending
curl -X POST $BASE/api/tickets/<ticketId>/status \
  -H "Authorization: Bearer $ADMIN_TOKEN" -H "Content-Type: application/json" -d '{"status":"Open"}'

# Rejected 后重发审批
curl -X POST $BASE/api/tickets/<ticketId>/approvals/resubmit -H "Authorization: Bearer $ADMIN_TOKEN"

# Admin 降级 High → Medium（清 ApprovalRequired、取消 Pending、写历史），之后可按普通工单关闭
curl -X PUT $BASE/api/tickets/<ticketId> \
  -H "Authorization: Bearer $ADMIN_TOKEN" -H "Content-Type: application/json" -d '{"priority":"Medium"}'
```

## 12. 测试与规则映射（108 个测试）

| 测试文件 | 数量 | 覆盖 |
| --- | --- | --- |
| `ModelTests` | 2 | 四张表名、两个 User→Ticket 外键与 Restrict/SetNull 删除行为、Ticket/Approval 的 Restrict；种子 8 用户（2 Admin / 3 Engineer / 3 Employee，跨 Facility / Production / Logistics，含 PBKDF2 哈希）+ 8 工单 + 3 待审批 + 部门（含工单归属部门）+ InProgress/Closed 约束 |
| `TicketServiceTests` | 41 | BR-01/02/03；v2.1 部门范围（跨部门/本部门 Closed 的详情/历史/审批/写操作 403、Employee 代建 403、报修人部门变更不导致工单范围漂移）、字段级权限（Title/Device 可改、Priority 403、Closed Title 409）、审批↔关闭联动（Pending/Rejected 409、Approved 可关闭）、Rejected 重发审批（仅 Admin，重复/无需审批 409）、High 降级取消审批（Cancelled + 历史 + 普通关闭、Engineer 降级 403）、审批通过与驳回/重复审批、简化 BR-04 重开、范围查询；v2.3 新增 `GetUsers` 范围（Employee 自己 / Engineer 本部门 / Admin 全部）。（**41 个原业务断言不变**） |
| `ApiTests` | 20 | `/health` 匿名、缺少 Bearer 401、三种身份登录后列表范围（8/4/2，base 档）、字段权限 API、High 创建→关闭 409→审批→关闭、Rejected→重发→审批→关闭 E2E、降级取消审批→关闭 E2E、跨部门详情/历史/审批/写操作 403、创建→分配→InProgress→关闭全流程、规则错误码 400/403/409；v2.2：重开 High 需重新审批 E2E、重开 Medium 直接关闭、同版本并发一个 200 一个 409 无静默覆盖、并发创建编号唯一、关闭 409 细分错误码；v2.3：`/api/users` 范围收窄（v2.9 起 8 账号，Facility 部门为 admin/employee3/engineer）、`/demo.html` 静态页内容、`/` 重定向（Week19 仅把认证 helper 从 `X-Demo-User` 适配为真实登录 Bearer，业务断言保留）；v2.7（Week23）：`GET /app` 302 重定向到 `/app/` |
| `AuthTests` | 14 | Week19：admin/employee/engineer 登录与 JWT claims（sub/Name/Role/department/issuer/audience）、错误密码/未知用户 401 `invalid_credentials`、缺失参数 400、无 token 401 + `WWW-Authenticate`、仅 `X-Demo-User` 401、篡改/过期 token 401、Token 身份优于演示头（Employee 仅 4 条）、Employee 审批 403、Engineer 关闭 403、工作台登录契约（登录框/sessionStorage/Authorization/Bearer/`approval_pending`/无 `X-Demo-User`）、PBKDF2 哈希与校验；Week20：工作台产品化契约（`overview` 仪表、`stat-*`、`btn-export`、导出接口引用、过期提示、无外部脚本） |
| `ExportTests` | 8 | Week20 新增：导出无 token 401 + `WWW-Authenticate`；Employee/Engineer 403 `forbidden`；Admin 200（`text/csv; charset=utf-8`、`Content-Disposition` 附件名、UTF-8 BOM、10 列表头、8 行按 ticketId 排序、Closed 工单 `closedAt`/`closedBy`、未关闭为空）；`status`/`priority`/`department` 过滤；High+Open 与 PAD 期望 `1,5,7` 一致；含逗号/引号标题的 CSV 转义保持 10 列；`/openapi/v1.json` 匿名 200 且含 `Bearer`/JWT/登录与导出路径；`/scalar/v1` 匿名 200 HTML |
| `MigrationTests` | 1 | 空库 `MigrateAsync` 建四表、唯一索引（`IX_mnt_User_mnt_EmployeeNo` / `IX_mnt_Ticket_mnt_TicketNumber`）、`mnt_Version` 列、`mnt_PasswordHash` 列、外键删除行为（RESTRICT / SET NULL），且迁移后可写入种子（8 用户/8 工单/3 审批，用户哈希以 `PBKDF2$` 开头） |
| `ReliabilityTests` | 9 | v2.2 重开策略（High 重开新建 Pending 并拦截关闭、旧审批保留审计、审批后可关闭；Medium 直接关闭；High 重开 InProgress 无负责人被 BR-02 拒）；乐观并发（过期 version 409 不覆盖、两个 DbContext 并发更新一个成功一个并发异常）；并发创建（4 并发不重复编号）；关闭 409 细分（pending/rejected/missing） |
| `PadCsvConsistencyTests` | 1 | PAD Excel 流输出 CSV（`#1/#5/#7`）与 admin 调 API `High + 未闭环` 结果一致，随 `dotnet test` / CI 自动执行 |
| `OpsHardeningTests` | 9 | Week22 新增：Production 默认不写演示账号（admin 登录 401 `invalid_credentials`）；`Seed:DemoUsers=true` 时写入并可登录见 8 条；Development 默认种子；Production 默认 `/openapi/v1.json` 与 `/scalar/v1` 均 404 且 `/health` 仍 200；`OpenApi:Enabled=true` 时文档 200 含 `OpsDesk API`/`securitySchemes`、Scalar 200；Development 下 `OpenApi:Enabled=false` 关闭；登录限流 5 次/分钟后第 6 次 429 ProblemDetails `rate_limited` + `Retry-After`；关闭 Pending High 失败后 Version/Status/ClosedAt/History/Approval 均未变（单次 SaveChanges 原子性）；v2.9 新增 `Auth:LoginRateLimit:PermitLimit=8` 可配置且 8 个演示账号全部可登录、第 9 次 429 |
| `RichDemoSeedTests` | 3 | v2.9 新增：`SeedRichDemo` 在 base 上追加 16 条（合计 24；状态 10/6/8、优先级 12/7/5、部门 9/10/5；审批 11 条：6 Pending / 4 Approved / 1 Rejected；High 需审批、非 High 无审批；InProgress 有负责人、Closed 有 ClosedAt/Closed 历史；幂等）；角色范围（admin/admin2 24、engineer 5、engineer2 7、engineer3 4、employee 10、employee2 5、employee3 5），Production/Logistics 的 `/api/users` 部门收窄；`Seed:DemoProfile=rich` 的 API 集成（admin2 24 条、#10 Approved、#20 Rejected、engineer3 4 条、employee2 5 条） |

## 13. 本机冒烟记录

### Week24 补充（v2.9 / 多角色丰富演示档）

- 种子：`PrototypeSeeder` 扩至演示账号 8 个（2 Admin / 3 Engineer / 3 Employee）；`SeedRichDemo` 追加 `#9–#24`（合计 24 条：Open 10 / InProgress 6 / Closed 8；High 12 / Medium 7 / Low 5；Facility 9 / Production 10 / Logistics 5；审批 6 Pending / 4 Approved / 1 Rejected）。
- 脚本：`scripts/run-local-demo.ps1 -RichDemo -KeepRunning`（退出码 0）：STEP 3 `profile=rich`；STEP 5 `verify-rich-demo.ps1` → `PASS: admin (all): 24 tickets`、状态/优先级/部门分布与审批/角色范围逐项 PASS、`MULTI_ROLE: PASS`；STEP 6 `EXPORT: ... (rows=24, cols=10, bytes=2347, bom=true)`、`EXPORT: PASS`、`SEED_PROFILE: rich`。
- 默认模式（base）回归：`run-local-demo.ps1` 仍 `RECONCILE: PASS`（`1,5,7`）、`EXPORT: EXEC (rows=8, cols=10, bytes=823, bom=true)`、`EXPORT: PASS`；`verify-pad-live.ps1` 仍 `PAD_LIVE: PASS`。
- 浏览器 UI 抽检（Playwright + 本机 Edge，1280×720 与 390×844）：登录页 8 账号两列布局无溢出（8 个 `.demo-account` 按钮，`scrollHeight=720`）；`employee2` 登录可见 5 条、`engineer3` 可见 4 条、`admin2` 可见 24 条且审批队列 6 条；390px 登录/仪表盘无横向溢出。
- 测试：`tests/OpsDesk.Tests` **108/108**（新增 `RichDemoSeedTests` 3 + 可配置限流 1）、全解决方案 **224/224**；登录限流默认仍 5 次/分钟，本地演示脚本显式设 100；`Auth__LoginRateLimit__PermitLimit=8` 测试验证 8 账号全部可登录、第 9 次 429。
- 前端：登录页 `DEMO_ACCOUNTS` 扩至 8 个多角色/多部门按钮与 `-RichDemo` 提示；`npm run build` 通过（CSS 22.24 kB / JS 605.65 kB，仍 >500 kB 未拆包）。
- 边界：PAD 输入/输出与 E2E 仍对应 base 8 条基线；v1.1 收尾已把演示视频与 **15 张前端截图**更新为 rich 档（8 账号 / 24 工单），并修复 rich 导出提示不再写死“8 条种子”；rich 仅用于多角色/多部门演示与 UI 证据，不改业务规则与导出列契约。

### Week24（2026-12-16，v2.8 / 作品化收口）

- 修复干净克隆体验：`scripts/run-local-demo.ps1` 升级为 6 步，STEP 1/6 自动 `npm ci`（缺 `node_modules` 时）+ `npm run build`，STEP 4/6 同时校验 `/demo.html` 与 `/app/` 200（`APP: .../app/ -> HTTP 200 (root div)`），支持 `-SkipWebBuild` 回退 `/demo.html`。
- 本机默认模式回归（删除 `wwwroot/app` 产物后运行，退出码 0）：`STEP 1/6` 重建 `index.html` 0.53 kB / CSS 22.01 kB / JS 604.75 kB；`APP ... 200`、`RECONCILE: PASS`、`EXPORT: PASS`、`WEB_APP: http://127.0.0.1:18090/app/`、`CLEANUP` 正常。
- `tests/OpsDesk.Tests` **104/104**、全解决方案 **220/220** 保持；`verify-pad-live.ps1` → `PAD_LIVE: PASS`。
- 作品包装：新增 `docs/architecture.md`、`docs/adr/0002-auth-jwt-demo-seed.md`、`0003-pad-export-contract.md`、`0004-local-first-docker-security.md`、`docs/opsdesk-demo-script.md`、`docs/interview-guide.md`、演示视频 `docs/demo/opsdesk-demo.mp4`（约 4 分 36 秒）与封面 `docs/images/opsdesk-demo-cover.png`；README 增加作品速览/视频/链接入口；无测试数字变化。
- 容器仍以 CI `opsdesk-docker` 为准（本机无 Docker）；PAD 仍桌面手动、验证脚本自动校验。

### Week23（2026-12-16，v2.7 / 新版 Web 前端）

- 测试：`tests/OpsDesk.Tests` **104/104**（新增 `ApiTests.AppRoute_RedirectsToTrailingSlashForStaticShell`）；全解决方案 **220/220**（Maintenance.Api 70 + GraphDemo 12 + TicketBot 34 + OpsDesk 104）。
- 前端构建（`apps/opsdesk-web`）：`npm run build` 通过；产物 `wwwroot/app/index.html` 0.51 kB、CSS 22.01 kB、JS 604.75 kB（>500 kB 未拆包提示）。
- 浏览器 E2E（`scripts/run-web-e2e.ps1 -ScreenshotDir docs\images`，Playwright + 本机 Edge）：退出码 0，`WEB_E2E: PASS (30 checks)`、`WEB_E2E_SCRIPT: PASS`；覆盖登录 → Dashboard（High 3 / 待审批 3 / 可见 8 / 已关闭 3）→ 筛选/空态 → 关闭被 409 `approval_pending` 拦截 → 审批通过 → 关闭 → 重开 High 新建 Pending → 报表 High+未闭环 #1/#5/#7 与 CSV 导出（BOM、10 列、8 行、文件名）→ 审批队列通过 #5 自动刷新为 2 → 390px 移动端 → employee 角色只读与导出禁用 → 无页面/控制台异常。
- 证据截图 10 张（`docs/images/opsdesk-web-*.png`）全部有内容并逐张核验。
- `run-local-demo.ps1`（`RECONCILE: PASS`、`EXPORT: PASS`）与 `verify-pad-live.ps1`（`PAD_LIVE: PASS`）保持通过；PAD 脚本与旧 `/demo.html` 不受影响。
- 容器：本机无 Docker；`Dockerfile.opsdesk` 新增 `node:24-alpine` 前端构建阶段，由 CI `opsdesk-web`（前端构建 + artifact）与 `opsdesk-docker`（`/app/` 含 `<div id="root">` 冒烟）验证。详见 [opsdesk-web.md](opsdesk-web.md)。

### Week22（2026-12-16，v2.6 / 运维与安全加固）

- 测试：`tests/OpsDesk.Tests` **103/103**（新增 `OpsHardeningTests` 8 个）；全解决方案 **219/219**（Maintenance.Api 70 + GraphDemo 12 + TicketBot 34 + OpsDesk 103）。
- `run-local-demo.ps1`（显式设置 `Seed__DemoUsers=true`、`OpenApi__Enabled=true`，退出码 0）：`RECONCILE: PASS`、`EXPORT: ... (rows=8, cols=10, bytes=823, bom=true)`、`EXPORT_OK`、`CLEANUP` 正常；`verify-pad-live.ps1` 仍 `PAD_LIVE: PASS`。
- Production 默认开关冒烟（`ASPNETCORE_ENVIRONMENT=Production`、不设 `Seed__DemoUsers`/`OpenApi__Enabled`）：

```text
PROD_HEALTH=Healthy
PROD_LOGIN_HTTP=401
PROD_OPENAPI_HTTP=404
PROD_SCALAR_HTTP=404
```

- 容器：本机未安装 Docker，`Dockerfile.opsdesk` 多阶段构建（非 root `app` UID 1654、curl healthcheck、`/app/data` 数据卷、JWT 仅环境变量）与 `docker-compose.opsdesk.yml` 的 build/healthy/登录导出/重启持久化由 CI 新增 job `OpsDesk Docker Build / Smoke` 验证（不影响既有 Maintenance Docker job）。详见 [opsdesk-ops.md](opsdesk-ops.md) §5。

### Week21（2026-12-16，PAD 实时导出闭环）

- 测试：`tests/OpsDesk.Tests` **95/95**；全解决方案 **211/211**（无 C# 变更；PAD 输出由脚本校验）。
- `run-local-demo.ps1`（默认模式，退出码 0）：STEP 1/5～STEP 5/5 完成，`RECONCILE: PASS`、`EXPORT: ...exports\opsdesk-tickets.csv (rows=8, cols=10, bytes=823, bom=true)`、`EXPORT_OK`、`EXPORT: PASS`、`CLEANUP` 正常。
- `verify-pad-live.ps1`（退出码 0）：

```text
PASS: export CSV: 10 columns / 8 rows (D:\work\dotnet-m365-learning\exports\opsdesk-tickets.csv)
PASS: daily report: 6/2/2/2/3/5 + 6 detail rows (2,4,5,6,7,8)
PASS: high priority CSV: 10 columns / 3 rows / ticketIds 1,5,7
PASS: archive: opsdesk-tickets-2026-12-13.csv exists (10 columns / 8 rows)
PAD_LIVE: PASS
```

- PAD 运行截图：`docs/images/opsdesk-pad-daily-live.png`（TicketDailyReport 读实时导出）、`docs/images/opsdesk-pad-high-live.png`（HighPriorityOpenTickets_Live）。
- 实时流产出：`daily-report-2026-12-13.md`（6/2/2/2/3/5 + 6 行明细 #2/#4/#5/#6/#7/#8）、`high-priority-open-2026-12-13.csv`（10 列/3 行 1,5,7）、`archive\opsdesk-tickets-2026-12-13.csv`（10 列/8 行）。

### Week20（2026-12-16，v2.5 / OpsDesk 产品化）

- 测试：`tests/OpsDesk.Tests` **95/95**；全解决方案 **211/211**（Maintenance.Api 70 + GraphDemo 12 + TicketBot 34 + OpsDesk 95）。
- 一键演示（改名后默认模式，退出码 0）：`STEP 1/4: building OpsDesk.Api ...`、`DB: ...opsdesk-demo-*.db`、`PASS ... 1,5,7`、`CLEANUP` 正常。
- 接口实测（本机 `http://127.0.0.1:18091`，先 `dotnet build -c Release` 后运行 `OpsDesk.Api.dll`）：
  `HEALTH=Healthy SERVICE=OpsDesk`、`OPENAPI_HTTP=200 LEN=12168`、`SCALAR_HTTP=200 HAS_SCALAR=True`、`ANON_EXPORT_HTTP=401`。
- 浏览器 E2E（Playwright + 本机 Edge，1440×1000）：

```text
ADMIN_USER=admin（王敏 · Admin · Facility）
STAT_HIGH=3
STAT_APPROVAL=3
STAT_VISIBLE=8
STAT_ROLE=Admin
EXPORT_VISIBLE=true
ACTION_HINT=Admin：审批通过/驳回、关闭、重开、重新发起审批可用；High 工单需审批通过后才能关闭。
BLOCKED=409 approval_pending 审批未通过（Pending）的 High 工单不能关闭，请先完成审批
CLOSED_MSG=HTTP 200 关闭工单成功：工单 #1 状态 Closed
EMPLOYEE_USER=employee（张伟 · Employee · Production）
EMPLOYEE_STAT_HIGH=2
EMPLOYEE_STAT_VISIBLE=4
EMPLOYEE_EXPORT_VISIBLE=false
EMPLOYEE_CLOSE_DISABLED=true
EMPLOYEE_APPROVE_DISABLED=true
EMPLOYEE_ACTION_HINT=Employee：只读自己创建的工单；审批/关闭/重开仅 Admin 可用（按钮已禁用）。
CONSOLE_ERRORS=1 :: Failed to load resource: the server responded with a status of 409 (Conflict)
```

> 唯一 console error 是刻意点击「关闭工单」触发 `409 approval_pending` 的浏览器网络日志（预期行为）。
> 新截图：`docs/images/opsdesk-admin-dashboard.png`、`docs/images/opsdesk-approval-409.png`、`docs/images/opsdesk-employee-view.png`。

### Week19（2026-12-16，v2.4 / OpsDesk 真实登录）

- 测试：`tests/OpsDesk.Tests` **86/86**；全解决方案 **202/202**。
- 一键演示（默认模式，退出码 0，对账经 JWT 登录）：见第 8 节输出；`RECONCILE: PASS`。
- 浏览器 E2E（Playwright + 本机 Edge，输入登录框 `admin / Admin#123`）：

```text
LOGIN_TITLE=OpsDesk · 设备维保工单工作台
TOKEN_STORED=true
CURRENT_USER=admin（王敏 · Admin · Facility）
TITLE=#1 空压机异响
CHIPS=#1#5#7
BLOCKED=409 approval_pending 审批未通过（Pending）的 High 工单不能关闭，请先完成审批
CLOSED_MSG=HTTP 200 关闭工单成功：工单 #1 状态 Closed
STATUS=Closed
```

退出登录后切 employee 验证（新开浏览器会话）：

```text
DETAIL_TITLE=#5 冷却塔水泵渗漏
EMPLOYEE_USER=employee（张伟 · Employee · Production）
EMPLOYEE_TICKETS=4
CLOSE_DISABLED=true
APPROVE_DISABLED=true
```

三张截图已用登录后的工作台重新截取（`docs/images/demo-workbench-admin.png`、`demo-workbench-409-approval-pending.png`、`demo-workbench-closed.png`）。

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

- **认证（v2.4 已升级）**：已从 `X-Demo-User` 演示头切换为真实 **PBKDF2 密码哈希 + JWT Bearer**（复用 Maintenance.Api 的 JwtOptions/JwtTokenService/IPasswordHasher/AuthService 思路）；`POST /api/auth/login` 使用 `EmployeeNo` 作登录名；所有受保护端点从 claims 取用户 Guid。仍**不是**生产级方案：没有 Entra ID/SSO、刷新令牌、服务端吊销/登出与失败锁定（Week22 已补按 IP 登录限流，默认 5 次/分钟且可配置、内存单实例）；工作台把 token 放 `sessionStorage` 是本地演示选择（生产需评估 HttpOnly Cookie/CSRF/XSS）。云端应使用 Entra ID + 安全角色。
- **规则载体**：规则写在应用服务层；云端应优先用 Dataverse Business Rule / 计算列 / 插件 / Power Automate，并按需配合安全角色；字段级权限可由列级安全 + 表单脚本/命令实现。
- **删除行为**：SQLite 用 `Restrict` / `SetNull` 近似 Dataverse 的 Restrict / Remove Link；`Cascade` 未使用（保护审计轨迹）。
- **角色范围**：用 `mnt_Ticket.mnt_Department`（创建时取报修人 `mnt_User.mnt_Department`）文本做部门近似（Engineer 仅本部门 Open/InProgress），没有真正的 Business Unit 实体、父子 BU 层级与记录共享。`/api/users` 已在 v2.3 收窄（Employee 自己 / Engineer 本部门 / Admin 全部），但同样基于文本部门。
- **审批**：`Cancelled` 是 v2.1 原型扩展；重开 High 重新审批在云端可用流/插件在状态变为 Open 时新建审批行实现（或审批记录按轮次分组）；需同步写入 v2.1/v2.2 设计文档。
- **表结构治理**：原型已改用 EF Core 迁移（`Data/Migrations` 入库：`InitialCreate` + `AddUserPasswordHash`）；由旧 `EnsureCreated` 建出的数据库没有 `__EFMigrationsHistory`，直接 `Migrate` 会因表已存在失败：本地原型可删除旧 `opsdesk.db` 重建，或手工补 baseline（把 `InitialCreate` 标记为已应用）。旧原型库升级到 v2.4 后，已有账号的 `mnt_PasswordHash` 为空（新列默认空串），需删库重建/重跑种子才能登录（新库与 `run-local-demo.ps1` 不受影响）；云端由解决方案（Unmanaged/Managed）+ 发布管线管理。
- **并发与事务**：原型用整型 `mnt_Version` 乐观并发（UPDATE 条件带旧版本）；Dataverse 对应机制是行版本/ETag 或并发插件，语义相近但实现不同。服务内多步写仍以单次 `SaveChanges` 语义为主，未显式包事务；如后续要求强一致可引入显式事务并补回滚测试。
- **编号并发**：`TicketNumber = Max+1` + 唯一索引 + 重试仅适用于 SQLite 单机演示；云端应使用 Dataverse 自动编号列（AutoNumber）。
- **审计**：原型没有 Dataverse 的 Audit History / 列级审计开关；历史表只记录业务动作。
- **项目命名**：Week20 已统一改名为 `src/OpsDesk.Api`、`tests/OpsDesk.Tests`、数据库 `opsdesk.db`；历史 Week19 验收记录中的旧名 `DataversePrototype` 保留说明，不改变当时事实。
- **OpenAPI/Scalar（v2.5）**：仅本地/演示用，未按生产环境关停或加鉴权；Scalar UI 需手动在 Authorize 填 Bearer token（无 OAuth 登录流）；生产化时按环境开关并评估暴露面。
- **CSV 导出（v2.5）**：仅 Admin；未含审批等待时长/驳回次数列（审批表未导出）；`closedBy` 由历史表推导（种子/正常关闭来自 `Closed` 历史，直接改库或缺失历史时为空）；导出为全量内存生成，适合当前 8 条演示数据，大数据量应改为流式输出。PAD 端到端接入已于 Week21 完成（见下条与 [opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)）。
- **PAD 实时导出（Week21）**：`exports\opsdesk-tickets.csv` 为生成物（`.gitignore` 忽略）；PAD `TicketDailyReport` / `HighPriorityOpenTickets_Live` 为桌面 GUI 流，需人工在 Power Automate Desktop 运行，不放入 CI、不由脚本自动触发；日期/文件名硬编码 2026-12-13；数据可复现依赖全新 DB 种子（工作台修改工单后需重新运行 `run-local-demo.ps1`）。旧 `samples\powerplatform\*.csv/xlsx` 与旧 Excel 流保留作样例/历史证据。
- **后续**：真实云端 Dataverse 落地仍「待租户」；PL-900 自测与演示视频后置；阶段三可复用 v2.5 工作台（登录+仪表+导出）、一键演示脚本、新三张截图与 5 步演示步骤；PAD 端到端见 [opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)。

## 15. 关联

- 核心后端 ADR：[adr/0001-core-backend.md](adr/0001-core-backend.md)
- 业务分析初稿：[business-analysis.md](business-analysis.md)
- Dataverse 四表模型 v2 / v2.1 规则：[powerplatform-data-model.md](powerplatform-data-model.md)（§1.9）
- PAD 日报与 Excel 流：[powerplatform-data-model.md](powerplatform-data-model.md) 第 2–3 节、[pad-excel-flow.md](pad-excel-flow.md)
- 对账脚本：`scripts/verify-pad-high-open.ps1`；一键演示：`scripts/run-local-demo.ps1`；CI 对账测试：`tests/OpsDesk.Tests/PadCsvConsistencyTests.cs`
- 工作台：`src/OpsDesk.Api/wwwroot/demo.html`；截图：`docs/images/opsdesk-admin-dashboard.png`、`docs/images/opsdesk-approval-409.png`、`docs/images/opsdesk-employee-view.png`（Week19 旧图 `demo-workbench-*.png` 保留作历史记录）
- 导出字段映射：`docs/business-analysis.md` §6.1；导出接口测试：`tests/OpsDesk.Tests/ExportTests.cs`
- PAD 实时闭环：`docs/opsdesk-pad-e2e.md`；脚本 `scripts/export-opsdesk-tickets.ps1`、`scripts/verify-pad-live.ps1`
- Power Platform 全景与 ALM：[powerplatform-fundamentals.md](powerplatform-fundamentals.md)
