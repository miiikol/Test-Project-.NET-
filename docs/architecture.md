# OpsDesk 架构说明（Week24 作品化 + 多角色丰富演示档）

- 日期：2026-12-17（2026-12-24 补充：8 个多角色/多部门演示账号与 `-RichDemo` 丰富演示档）
- 范围：OpsDesk 设备维保工单闭环平台（核心 API `src/OpsDesk.Api`、新版 Web 前端 `apps/opsdesk-web`、本地演示/容器/CI 与 PAD 自动化链路）
- 关联：[README](../README.md)、[业务分析](business-analysis.md)、[原型与 API](dataverse-prototype.md)、[新版 Web 前端](opsdesk-web.md)、[运维与安全边界](opsdesk-ops.md)、[PAD 实时闭环](opsdesk-pad-e2e.md)、[ADR-0001](adr/0001-core-backend.md)、[ADR-0002](adr/0002-auth-jwt-demo-seed.md)、[ADR-0003](adr/0003-pad-export-contract.md)、[ADR-0004](adr/0004-local-first-docker-security.md)

## 1. 背景与约束

OpsDesk 面向设备科的维修工单闭环：**报修 → 分配 → 处理 → 高优先级审批 → 关闭 → 重开/复审 → 日报/高优先级清单/归档**。

设计约束：

- **无 M365 / Entra / Dataverse 租户**：本地优先，不伪造云端结果；`Maintenance.Api`、Teams Tab/Bot、Graph/SharePoint 保留为 v0 / 预研附录，不参与主流程。
- **角色与范围**：Employee 只看自己创建的工单；Engineer 只看本部门且未闭环的工单；Admin 看全部并执行审批/关闭/重开/重新发起/导出。
- **高风险规则**：High 且未闭环的工单需要审批（`ApprovalRequired=true`）；最新审批不是 `Approved` 时禁止关闭；重开 High 自动新建 `Pending`；仅最新审批为 `Rejected` 时可重新发起审批；High 降级为 Medium/Low 时取消 `Pending`。
- **求职作品定位**：单仓库可复现，本地一条命令启动，测试/CI/文档/视频证据齐全，边界诚实可核验。

## 2. 系统上下文（Context）

```mermaid
flowchart LR
    subgraph Users["使用者"]
        Admin["Admin 管理员"]
        Engineer["Engineer 工程师"]
        Employee["Employee 报修人"]
    end

    subgraph OpsDesk["OpsDesk 系统（本地/容器）"]
        Web["新版 Web 前端 /app/ (React + Fluent UI)"]
        Legacy["保底工作台 /demo.html (原生静态页)"]
        API["OpsDesk.Api (.NET 10 Minimal API)"]
        DB[("SQLite opsdesk.db / 卷 /app/data")]
        Web --> API
        Legacy --> API
        API --> DB
    end

    subgraph Automation["自动化与运维（本机/CI）"]
        Scripts["scripts/run-local-demo.ps1 / run-web-e2e.ps1"]
        PAD["Power Automate Desktop 桌面流（手动运行）"]
        Export["exports/opsdesk-tickets.csv"]
        Verify["scripts/verify-pad-live.ps1"]
        CI["GitHub Actions 5 jobs"]
    end

    Admin --> Web
    Engineer --> Web
    Employee --> Web
    Admin --> Legacy
    Scripts --> API
    Scripts --> Export
    API --> Export
    Export --> PAD
    PAD --> Verify
    Export --> Verify
    CI -->|build / test / frontend build / docker smoke| OpsDesk
```

说明：

- 浏览器只调用 `OpsDesk.Api` 同源接口：生产由 API 托管前端静态文件（`/app/` 与 `/demo.html`）；开发时 Vite 5174 把 `/api`、`/health` 代理到 `http://127.0.0.1:18090`。
- PAD 是 Windows 桌面 GUI 流，由人手动运行，不由脚本/CI 触发；脚本只负责准备输入、触发 API 与校验输出。
- CI 共 5 个 job：`Build / Test / Coverage`、`Teams Tab Build`、`OpsDesk Web Build`、`OpsDesk Docker Build / Smoke`、`Docker Build / Health Smoke`。

## 3. 容器 / 组件视图

| 组件 | 位置 | 职责 |
| --- | --- | --- |
| OpsDesk.Api | `src/OpsDesk.Api` | Minimal API：JWT 认证、工单领域规则、CSV 导出、静态托管、健康检查、限流、ProblemDetails 映射 |
| 新版 Web 前端 | `apps/opsdesk-web` → `src/OpsDesk.Api/wwwroot/app` | React 19 + TypeScript + Vite 8.4.2 + Fluent UI 9；hash 路由（`#/login`、`#/dashboard`、`#/tickets`、`#/tickets/:id`、`#/approvals`、`#/reports`） |
| 保底工作台 | `src/OpsDesk.Api/wwwroot/demo.html` | 原生单文件静态页，不引框架/CDN；无构建依赖的保底审批入口 |
| 数据层 | `src/OpsDesk.Api/Data` | EF Core 10 + SQLite；迁移 `InitialCreate`、`AddUserPasswordHash`；实体 `MntUser` / `MntTicket` / `MntTicketHistory` / `MntApproval`；幂等种子 `PrototypeSeeder`（8 个多角色/多部门演示账号；`Seed:DemoProfile` 默认 `base` 8 条工单，可选 `rich` 追加 `#9–#24` 共 24 条） |
| 安全组件 | `src/OpsDesk.Api/Security` | `JwtOptions`、`JwtTokenService`（HS256）、`IPasswordHasher` / `Pbkdf2PasswordHasher` |
| 服务层 | `src/OpsDesk.Api/Services` | `AuthService`（登录）、`TicketService`（范围查询、审批/关闭/重开/重新发起/降级/并发） |
| API 端点 | `src/OpsDesk.Api/Api` | `AuthEndpoints`、`TicketEndpoints`、`ExportEndpoints`、`CurrentUser`（从 JWT claims 取 actor） |
| 本地脚本 | `scripts` | `run-local-demo.ps1`（6 步：构建前端→构建 API→启动→检查页面→对账/角色校验→导出；`-RichDemo` 切换 24 条丰富演示档）、`start-opsdesk.ps1`（一键启动 + 浏览器，`-RichDemo`/`-Fresh`）、`run-web-e2e.ps1`、`export-opsdesk-tickets.ps1`、`verify-pad-live.ps1`、`verify-pad-high-open.ps1`、`verify-rich-demo.ps1` |
| 容器 | `Dockerfile.opsdesk` + `docker-compose.opsdesk.yml` | 多阶段：`node:24-alpine` 构建前端 → `sdk:10.0` 发布 → `aspnet:10.0` 运行时；非 root `app`（UID 1654）、`HEALTHCHECK /health`、卷 `/app/data`、`JWT_SIGNING_KEY` 必填 |
| CI | `.github/workflows/ci.yml` | 离线测试/覆盖率、Teams Tab 构建、OpsDesk Web 构建、OpsDesk Docker smoke、v0 Maintenance Docker smoke |

后端 HTTP 管线顺序（`Program.cs`）：EF 迁移/可选种子 → 业务异常→ProblemDetails 中间件 → `/app` 精确路径重定向 → 静态文件（`UseDefaultFiles`/`UseStaticFiles`）→ `UseRateLimiter` → `UseAuthentication` → `UseAuthorization` → `/health`、可选 OpenAPI/Scalar、`/api/*` 端点。

## 4. 数据模型（ER）

```mermaid
erDiagram
    MNT_USER ||--o{ MNT_TICKET : "RequesterId (Restrict)"
    MNT_USER |o--o{ MNT_TICKET : "AssigneeId (SetNull)"
    MNT_TICKET ||--o{ MNT_TICKET_HISTORY : "TicketId (Restrict)"
    MNT_TICKET ||--o{ MNT_APPROVAL : "TicketId (Restrict)"
    MNT_USER ||--o{ MNT_APPROVAL : "ApproverId (Restrict)"

    MNT_USER {
        guid Id PK
        string EmployeeNo UK "兼登录名"
        string Name
        string Email
        string Role "Employee/Engineer/Admin"
        string Department
        string PasswordHash "PBKDF2"
    }
    MNT_TICKET {
        guid Id PK
        int TicketNumber UK "Max+1 并发重试"
        string Title
        string Device
        string Department
        string Status "Open/InProgress/Closed"
        string Priority "Low/Medium/High"
        guid RequesterId FK
        guid AssigneeId FK "可空"
        datetime CreatedAt
        datetime ClosedAt "可空"
        bool ApprovalRequired
        int Version "乐观并发"
    }
    MNT_TICKET_HISTORY {
        guid Id PK
        guid TicketId FK
        string Action
        guid ChangedById
        datetime ChangedAt
        string Note
    }
    MNT_APPROVAL {
        guid Id PK
        guid TicketId FK
        guid ApproverId
        string Decision "Pending/Approved/Rejected/Cancelled"
        string Comment
        datetime CreatedAt
        datetime DecidedAt "可空"
    }
```

- 枚举按字符串存储，API JSON 也用字符串枚举（`JsonStringEnumConverter`）。
- 唯一索引：`mnt_User.mnt_EmployeeNo`、`mnt_Ticket.mnt_TicketNumber`；`mnt_Ticket.mnt_Version` 作为 EF 并发令牌。
- 关闭校验以**最新审批（按 `CreatedAt`）** 为准；历史审批保留用于审计。

## 5. 核心数据流

### 5.1 登录与每次请求鉴权

```mermaid
sequenceDiagram
    participant B as 浏览器（/app/ 或 /demo.html）
    participant A as OpsDesk.Api
    participant D as SQLite
    B->>A: POST /api/auth/login {username, password}
    A->>A: 按 IP 限流（默认 5 次/分钟，Auth:LoginRateLimit:PermitLimit 可配置；超限 429 rate_limited）
    A->>D: 查 mnt_User（EmployeeNo）
    A->>A: PBKDF2 校验口令
    A-->>B: 200 {accessToken, tokenType=Bearer, expiresAt, user}
    Note over B: 会话存 sessionStorage opsdesk_app_session
    B->>A: GET /api/tickets（Authorization: Bearer token）
    A->>A: JwtBearer 校验 issuer/audience/签名/有效期
    A->>A: 从 claims 取 MntUser.Id 作为 actorId
    A->>D: 按角色范围查询工单
    A-->>B: 200 TicketDto[]（或 401/403/409 ProblemDetails）
```

- 除 `/api/auth/login` 外所有 `/api/*` 需要 Bearer；`/health`、`/app/`、`/demo.html`、`/` 匿名（静态壳匿名，页面内数据仍需登录）。
- 401 返回 `WWW-Authenticate: Bearer` + ProblemDetails `code=unauthorized`；前端收到 401 自动清会话、提示过期并回登录页。

### 5.2 High 工单：关闭被 409 拦截 → 审批 → 关闭 → 重开

```mermaid
sequenceDiagram
    participant U as Admin（/app/ #/tickets/:id）
    participant A as OpsDesk.Api TicketService
    participant D as SQLite
    U->>A: POST /api/tickets/{id}/status {status: Closed, version}
    A->>D: 取工单 + 最新审批
    A-->>U: 409 ProblemDetails code=approval_pending（最新审批 Pending）
    U->>A: POST /api/tickets/{id}/approvals {decision: Approved, comment, version}
    A->>D: 写 Approval=Approved + History + Version+1（单次 SaveChanges）
    A-->>U: 200
    U->>A: POST /api/tickets/{id}/status {status: Closed, version}
    A->>D: 校验最新审批 Approved → 置 Closed/ClosedAt + History + Version+1
    A-->>U: 200
    U->>A: POST /api/tickets/{id}/status {status: Open, version}
    A->>D: 重开 High：清 ClosedAt、ApprovalRequired=true、新建 Pending 审批 + History
    A-->>U: 200（再次关闭需重新审批）
```

- 409 子错误码：`approval_pending`（最新 Pending）、`approval_rejected`（最新 Rejected）、`approval_missing`（无审批记录）、`concurrency_conflict`（版本过期）、`ticket_number_conflict`（编号重试耗尽）。
- 关闭 Medium/Low 不需要审批；Admin 将 High 降级为 Medium/Low 时清 `ApprovalRequired`、把 `Pending` 置为 `Cancelled` 并写历史。
- 返回新 `version`，前端下一次写操作需带最新版本；`version` 过期返回 409 且不静默覆盖。

### 5.3 导出 → PAD → 自动校验

```mermaid
flowchart LR
    A["Admin 登录（JWT）"] -->|GET /api/exports/tickets.csv| E["CSV 响应：UTF-8 BOM + 固定 10 列"]
    E --> F["exports/opsdesk-tickets.csv（base 档 8 行 / rich 档 24 行）"]
    F --> P1["PAD TicketDailyReport（手动运行）"]
    F --> P2["PAD HighPriorityOpenTickets_Live（手动运行）"]
    P1 --> R1["daily-report-2026-12-13.md（6/2/2/2/3/5 + 6 行）"]
    P2 --> R2["high-priority-open-2026-12-13.csv（1,5,7）+ archive/"]
    R1 --> V["scripts/verify-pad-live.ps1 → PAD_LIVE: PASS"]
    R2 --> V
```

- 导出仅 Admin 可用（Employee/Engineer 403 `forbidden`）；支持 `status`/`priority`/`department` 查询过滤。
- 固定 10 列表头：`ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired`；文件名 `opsdesk-tickets-<yyyyMMdd>.csv`。
- 契约细节与取舍见 [ADR-0003](adr/0003-pad-export-contract.md)；PAD 两条流操作步骤见 [opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)。

## 6. 状态机与业务规则

```mermaid
stateDiagram-v2
    [*] --> Open: 创建工单
    Open --> InProgress: 分配负责人 / 开始处理
    Open --> Closed: 关闭（High 需最新审批 Approved）
    InProgress --> Closed: 关闭（High 需最新审批 Approved）
    Open --> Open: 重开 High 需新建 Pending 审批
    InProgress --> InProgress: 重开 High 需新建 Pending 审批
    Closed --> Open: Admin 重开（High 自动新建 Pending）
    Closed --> InProgress: Admin 重开（原状态恢复）
```

审批状态：

```mermaid
stateDiagram-v2
    [*] --> Pending: 创建 High 未闭环 / 重开 High
    Pending --> Approved: Admin 通过（可带意见）
    Pending --> Rejected: Admin 驳回（可带意见）
    Pending --> Cancelled: High 降级为 Medium/Low
    Rejected --> Cancelled: 重新发起审批后旧记录保留
    Rejected --> Pending: Admin 重新发起审批（新建记录）
    Approved --> [*]: 保留审计；关闭依据最新审批
```

规则与测试映射（完整表见 [dataverse-prototype.md](dataverse-prototype.md) §6/§12）：

| 规则 | 摘要 | 主要测试 |
| --- | --- | --- |
| BR-01 / BR-02 / BR-03 | 状态流转、InProgress 需负责人、关闭约束 | `TicketServiceTests`、`ApiTests`、`ReliabilityTests` |
| 角色范围 | Employee 仅自己；Engineer 本部门且 Open/InProgress；Admin 全部（列表/详情/历史/审批/写操作一致） | `TicketServiceTests`、`ApiTests`、`AuthTests` |
| 字段级权限 | Employee 只能改自己未关闭工单的 Title/Device；改 Priority 403；Closed 改 Title 409 | `TicketServiceTests`、`ApiTests` |
| 审批↔关闭联动 | 最新审批 `Approved` 才可关闭；Pending/Rejected/缺失分别 409 子错误码 | `TicketServiceTests`、`ReliabilityTests` |
| 重开与降级 | 仅 Admin 可重开；重开 High 新建 Pending；降级 High 取消 Pending | `TicketServiceTests`、`ReliabilityTests`、`ApiTests` |
| 并发与原子性 | `Version` 乐观并发；`TicketNumber` 并发重试；写操作单次 `SaveChanges` 隐式事务 | `ReliabilityTests`、`OpsHardeningTests` |

## 7. 安全设计

| 主题 | 实现 | 边界 / 取舍 |
| --- | --- | --- |
| 认证 | `POST /api/auth/login`（EmployeeNo + 密码）→ HS256 JWT，校验 issuer/audience/签名/有效期（默认 60 分钟、时钟偏移 30 秒） | 无刷新令牌/服务端吊销；密钥轮换需重启并重新登录；详见 [ADR-0002](adr/0002-auth-jwt-demo-seed.md) |
| 口令存储 | PBKDF2-HMACSHA256，随机 16 字节盐、10 万次迭代、32 字节密钥、固定时间比较 | 演示口令公开，仅用于本地演示 |
| 授权 | JWT claims 角色 + 服务层范围校验 + 端点授权策略（如导出仅 Admin） | 部门为文本字段近似，云端可映射 Business Unit/安全角色 |
| 登录限流 | ASP.NET Core Rate Limiter：按 IP 固定窗口默认 5 次/分钟（`Auth:LoginRateLimit:PermitLimit` 可配置，<=0 回退 5），超限 429 `rate_limited` + `Retry-After` | 单实例内存计数；未配置可信反向代理头；多实例需分布式限流；本地演示脚本显式设 100 以支持 8 个演示账号快速切换 |
| 安全默认值 | `Seed__DemoUsers`、`OpenApi__Enabled` 在 Production 默认关闭；本地 compose/一键脚本显式开启并注明仅演示 | 无生产管理员 Bootstrap 流程；详见 [ADR-0004](adr/0004-local-first-docker-security.md) |
| 密钥管理 | 仅 User Secrets 或环境变量 `Jwt__SigningKey`（≥32 字符）；仓库不提交真实密钥；测试/临时脚本使用随机/固定测试常量 | 容器示例密钥仅 CI 一次性 smoke 用 |
| 错误暴露 | 统一 ProblemDetails（`application/problem+json`）+ `code` 字段；不返回堆栈 | 无集中式审计/指标栈（见 §10） |
| 前端登录态 | `sessionStorage` 存 JWT（`opsdesk_app_session`），请求带 `Authorization: Bearer`，401 自动清会话回登录页，退出清空；静态资源同源无 CORS | 生产需评估 HttpOnly Cookie/CSRF/XSS；无 SSO/Entra；演示账号一键填入仅本地演示 |
| 静态托管 | API 托管 `wwwroot/app`（新版前端）与 `wwwroot/demo.html`（保底）；`/app` → `/app/` 精确重定向 | 静态壳匿名，数据仍受 JWT 保护 |

## 8. 一致性与故障处理

- **事务边界**：`TicketService` 所有写操作（Create/Update/Assign/ChangeStatus/DecideApproval/ResubmitApproval）均为单次 `SaveChangesAsync`，EF Core 使用隐式事务；`CreateAsync` 的编号重试每次只调用一次 `SaveChangesAsync`，失败时 `ChangeTracker.Clear()` 丢弃后重试。审计结论是不拆显式事务（见 [opsdesk-ops.md](opsdesk-ops.md) §4.4）。
- **乐观并发**：`mnt_Ticket.mnt_Version` 为并发令牌，每次写操作 +1；过期版本返回 409 `concurrency_conflict`，测试验证无静默覆盖。
- **编号并发**：`TicketNumber = Max+1`，撞唯一索引/SQLite 写锁时清理跟踪并重试，耗尽返回 409 `ticket_number_conflict`。
- **失败原子性**：关闭 Pending High 被 409 拒绝后，工单 `Version`/`Status`/`ClosedAt`、历史数量、审批数量与状态均未变化（`OpsHardeningTests`）。
- **前端错误处理**：统一 `ApiError`（status/code/title/detail/retryAfter）；409 子错误码映射为中文可读文案；操作失败展示错误横幅并保留/刷新详情；页面加载失败提供重试按钮；网络错误提示检查 API。
- **典型故障**：API 未启动 → 前端网络错误提示；token 过期 → 401 → 回登录页并提示；并发编辑 → 409 `concurrency_conflict` → 刷新重试；慢请求 → skeleton 保持布局稳定。

## 9. 部署与运维

### 9.1 本地开发/演示

| 方式 | 前端 | 数据库 | 演示种子/OpenAPI | 入口 |
| --- | --- | --- | --- | --- |
| `scripts/run-local-demo.ps1` | 脚本 STEP 1/6 自动 `npm ci`（缺依赖时）+ `npm run build`，并校验 `/app/` 200；`-SkipWebBuild` 可跳过（仍用 `/demo.html`） | `%TEMP%\opsdesk-demo-*.db` 全新临时库，退出清理进程 | 显式 `Seed__DemoUsers=true`、`Seed__DemoProfile=base|rich`、`OpenApi__Enabled=true`、`Auth__LoginRateLimit__PermitLimit=100`（仅本地演示） | `/app/`；`/demo.html` 保底 |
| `scripts/start-opsdesk.ps1`（或根目录 `start-opsdesk.cmd` / `start-opsdesk-demo.cmd`） | 自动构建前端（`-SkipWebBuild` 可跳过）与 API，新窗口启动 API 并打开浏览器 | 默认 `%LOCALAPPDATA%\OpsDesk\opsdesk.db`（`-Fresh` 重置；`-RichDemo` 切 24 条） | 显式 `Seed__DemoUsers=true`、`Seed__DemoProfile=base|rich`、`OpenApi__Enabled=true`、`Auth__LoginRateLimit__PermitLimit=100` | `/app/` 或 `/demo.html` 保底 |
| `dotnet run --project src/OpsDesk.Api --launch-profile http` | 需先在 `apps/opsdesk-web` 执行 `npm run build`；或另起 `npm run dev`（5174 代理到 18090） | `src/OpsDesk.Api` 工作目录 `opsdesk.db` | Development 默认开启（种子默认 base 8 条；`Seed__DemoProfile=rich` 可选） | `/app/`、`/demo.html`、`/scalar/v1` |
| `docker compose -f docker-compose.opsdesk.yml up -d --build` | 镜像内 `node:24-alpine` 阶段自动构建 | 命名卷 `opsdesk-data:/app/data/opsdesk.db` | compose 显式开启（仅本地演示；默认 base 8 条） | `http://localhost:18090/app/` |

### 9.2 容器镜像（`Dockerfile.opsdesk`）

多阶段构建：

1. `node:24-alpine AS web-build`：复制 `package.json`/`package-lock.json` → `npm ci` → 复制 `apps/opsdesk-web` → `npm run build`（输出到 `/src/src/OpsDesk.Api/wwwroot/app`）。
2. `mcr.microsoft.com/dotnet/sdk:10.0 AS build`：`dotnet restore` → 复制 API 源码 → 从 web-build 复制前端产物到 `src/OpsDesk.Api/wwwroot/app/` → `dotnet publish`。
3. `mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime`：安装 `curl` 供 healthcheck，`/app/data` chown 给内置 `app`（UID 1654），`USER app`，`EXPOSE 8080`，`HEALTHCHECK` 请求 `/health`，`JWT_SIGNING_KEY` 通过 `Jwt__SigningKey` 注入。

`.dockerignore` 排除 `**/node_modules`、`**/*.tsbuildinfo`、`src/OpsDesk.Api/wwwroot/app`；镜像不依赖本机/仓库生成物。数据卷备份/重置见 [opsdesk-ops.md](opsdesk-ops.md) §2.2。

### 9.3 CI（`.github/workflows/ci.yml`）

| Job | 运行环境 | 验证内容 |
| --- | --- | --- |
| `build-test-coverage`（Build / Test / Coverage） | windows-latest | restore/build；Maintenance 70、GraphDemo 12、TicketBot 34、OpsDesk 108（合计 224）离线测试；覆盖率门禁；发布/上传 artifact |
| `frontend`（Teams Tab Build） | ubuntu-latest | v0 Teams Tab `npm ci` + `npm run build` + 打包脚本 |
| `opsdesk-web`（OpsDesk Web Build） | ubuntu-latest | `apps/opsdesk-web` `npm ci` + `npm run build`（TypeScript + Vite）→ 上传 `wwwroot/app` artifact |
| `opsdesk-docker`（OpsDesk Docker Build / Smoke） | ubuntu-latest | compose config/build、非 root UID、等 healthy、`/health`、`/demo.html`、`/app/` 含 `<div id="root">`、admin 登录 + CSV 导出 base 档 8 行 + OpenAPI/Scalar、restart 后仍 healthy 且 8 条工单（compose 未设 `Seed:DemoProfile`，默认 base） |
| `docker`（Docker Build / Health Smoke） | ubuntu-latest | v0 Maintenance.Api compose 构建/健康/生产默认 404 检查 |

PAD 桌面 GUI 与浏览器 E2E（Playwright 依赖本机 Edge）不进入 CI；E2E 由 `scripts/run-web-e2e.ps1` 本机执行。

## 10. 可观测性

- `/health` 匿名返回 `{ status: "Healthy", service: "OpsDesk" }`，容器 `HEALTHCHECK` 与脚本健康等待均依赖它。
- 启动日志打印 `Seed:DemoUsers` / `Seed:DemoProfile` / `OpenApi:Enabled` 与登录限流阈值（不输出密钥或口令）；ASP.NET Core 默认请求/异常日志输出到控制台，CI 失败时打印 `docker compose logs`。
- 统一 ProblemDetails 返回可读 `title`/`detail`/`code`，便于前端与脚本定位；无分布式追踪、指标面板或集中日志（如后续上云再补 OpenTelemetry/日志采集）。

## 11. 测试策略与证据

| 层次 | 工具/位置 | 覆盖 |
| --- | --- | --- |
| 领域/服务单测 | xUnit `tests/OpsDesk.Tests`（TicketService 41、Model 2、Reliability 9、RichDemoSeed 3 等） | 规则、范围、字段权限、审批生命周期、并发、原子性、多角色/多部门种子分布与幂等 |
| API 集成测试 | `WebApplicationFactory`（Api 20、Auth 14、Export 8、OpsHardening 9、Migration 1、PadCsv 1、RichDemoSeed 3） | 真实 HTTP 管线、JWT/401/403/409、导出契约、开关/可配置限流、`/app` 重定向、rich 档多角色范围 |
| 浏览器 E2E | `scripts/run-web-e2e.ps1` + `apps/opsdesk-web/e2e/opsdesk-web.e2e.mjs`（Playwright + 本机 Edge） | 30 checks：登录 → Dashboard → 筛选/空态 → 409 拦截 → 审批 → 关闭 → 重开 → CSV 导出 → 审批队列 → 390px → 角色只读 → 无异常（基于 base 8 条） |
| PAD 输出校验 | `scripts/verify-pad-live.ps1`、`PadCsvConsistencyTests` | base 档导出 10 列/8 行、日报 6/2/2/2/3/5 + 6 行、高优先级 10 列/3 行（1,5,7）、归档 |
| 容器/前端构建 | CI `opsdesk-web` / `opsdesk-docker` | 前端 `npm ci`+`npm run build`；镜像内多阶段构建与 `/app/` 冒烟 |

当前数字：OpsDesk **108/108**、全解决方案 **224/224**；E2E **30 checks PASS**；`run-local-demo.ps1`（base 与 `-RichDemo`）与 `verify-pad-live.ps1` PASS；CI 5 job 绿（PR #24 run `49821507492` / main run `49822105755`）。

## 12. 已知边界与后续演进

- **无租户**：不包含真实 Dataverse/Entra/Teams/Graph/SharePoint 集成；v0 Maintenance.Api、Teams Tab/Bot、Graph/SharePoint 为历史预研附录/Stretch。拿到租户后的第一步见 [interview-guide.md](interview-guide.md) Tenant Sprint。
- **单机 SQLite**：不支持多副本并发写/横向扩展；备份/重置见 [opsdesk-ops.md](opsdesk-ops.md) §2.2；上云可切换 SQL Server/Azure SQL。
- **认证边界**：无刷新令牌/服务端吊销/SSO/Entra；生产需评估 HttpOnly Cookie、CSRF、XSS 与密钥轮换。
- **限流/转发头**：内存单实例、按连接 IP；反向代理部署需配置可信代理头并改为分布式限流。
- **生产账号初始化**：Production 默认不写入演示种子，无正式 Bootstrap 管理员流程。
- **PAD**：桌面 GUI 流手动运行、不进 CI；输出日期/文件名仍硬编码 `2026-12-13`；数据确定性依赖全新种子库（base 档 8 条；`-RichDemo` 的 24 条导出不适用于 PAD 对账；E2E 仍基于 base 档，演示视频与前端截图在 v1.1 收尾中已更新为 rich 档）。
- **前端**：JS 单包约 605.79 kB（gzip 168.66 kB）未做路由级拆包；浏览器 E2E 仅本机 Edge，未进 CI；`wwwroot/app` 为 gitignore 构建产物（`run-local-demo.ps1` 已自动构建，`-SkipWebBuild` 时使用 `/demo.html`）。
- **Docker 本机未实跑**：本机无 Docker CLI，容器验收以 CI `opsdesk-docker` 通过为准。
- **可观测性**：无集中指标/追踪；仅有 `/health`、启动开关日志与默认控制台日志。

## 13. 关联文档

- 业务与验收口径：[business-analysis.md](business-analysis.md)
- 原型规则/API/测试映射/冒烟记录：[dataverse-prototype.md](dataverse-prototype.md)
- 新版 Web 前端：[opsdesk-web.md](opsdesk-web.md)
- 运维、Docker、安全边界与事务审计：[opsdesk-ops.md](opsdesk-ops.md)
- PAD 实时闭环：[opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)
- 决策记录：[ADR-0001](adr/0001-core-backend.md)、[ADR-0002](adr/0002-auth-jwt-demo-seed.md)、[ADR-0003](adr/0003-pad-export-contract.md)、[ADR-0004](adr/0004-local-first-docker-security.md)
- 演示脚本与视频：[opsdesk-demo-script.md](opsdesk-demo-script.md)
- 面试与作品集指南：[interview-guide.md](interview-guide.md)
