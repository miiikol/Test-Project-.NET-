# OpsDesk — 设备维保工单闭环平台

OpsDesk 是一个设备维修工单闭环系统：报修 → 分配 → 处理 → 高优先级审批 → 关闭 → 重开/复审 → 日报与高优先级清单。
核心后端为 `src/OpsDesk.Api`（Week20 由 `src/DataversePrototype` 统一改名而来），基于 .NET 10 Minimal API + EF Core SQLite，提供真实 JWT/PBKDF2 登录、四表模型、审批↔关闭联动、部门/字段权限、乐观并发、EF Core 迁移、原生审批工作台 `/demo.html` 与 PAD 自动化接入。
`Maintenance.Api`、Teams Tab/Bot、Graph/SharePoint 保留为 **v0 历史版本 / M365 预研附录**（无 M365 依赖，不作为 Must-have）。

## 最终项目方向（2026-12-16）

**最终项目方向：C（全栈业务应用/技术顾问）；核心（二次修订）：OpsDesk（`src/OpsDesk.Api`，Week20 由 `DataversePrototype` 改名）为 System of Record；`Maintenance.Api`/Teams 为 v0/M365 附录；工作台/PAD/业务分析为 Must-have；M365 为附录/Stretch。**

- 最终实战项目 Brief：[FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md)
- 核心切换 ADR：[docs/adr/0001-core-backend.md](docs/adr/0001-core-backend.md)
- 业务分析初稿：[docs/business-analysis.md](docs/business-analysis.md)
- 核心规则与 API（v2.4 / OpsDesk）：[docs/dataverse-prototype.md](docs/dataverse-prototype.md)
- Dataverse 模型与 PAD：[docs/powerplatform-data-model.md](docs/powerplatform-data-model.md)、[docs/pad-excel-flow.md](docs/pad-excel-flow.md)、**Week21 实时闭环 [docs/opsdesk-pad-e2e.md](docs/opsdesk-pad-e2e.md)**
- 运维与安全边界（Week22）：[docs/opsdesk-ops.md](docs/opsdesk-ops.md)
- **新版 Web 前端（Week23，`/app/`）：[docs/opsdesk-web.md](docs/opsdesk-web.md)**
- **架构说明（Week24 作品化）：[docs/architecture.md](docs/architecture.md)**
- **决策记录 ADR：[0001 核心选择](docs/adr/0001-core-backend.md)、[0002 JWT/种子](docs/adr/0002-auth-jwt-demo-seed.md)、[0003 PAD 导出契约](docs/adr/0003-pad-export-contract.md)、[0004 本地优先/Docker/安全默认](docs/adr/0004-local-first-docker-security.md)**
- **演示视频与分镜：[docs/demo/opsdesk-demo.mp4](docs/demo/opsdesk-demo.mp4)（v1.1 · 约 4 分 29 秒，rich 多角色版）· [docs/opsdesk-demo-script.md](docs/opsdesk-demo-script.md)**
- **面试与作品集指南：[docs/interview-guide.md](docs/interview-guide.md)**
- 阶段三验收（无租户版）：[ACCEPTANCE_STAGE3.md](ACCEPTANCE_STAGE3.md)
- 5 步演示脚本：[docs/dataverse-prototype.md](docs/dataverse-prototype.md) §10

## 作品速览（约 100 字）

> **OpsDesk** 是一个本地优先的设备维保工单闭环平台：报修 → 派单 → High 高风险审批 ↔ 关闭 → 重开/复审 → CSV 导出 → PAD 实时日报/高优先级/归档。.NET 10 + EF Core SQLite + JWT/RBAC 后端，React 19 + Fluent UI 9 新版 Web 前端，Docker 多阶段与 5 job CI；108/224 测试、30 项 E2E、PAD 自动校验。无租户环境不伪造云上结果，边界全部如实记录。

[![OpsDesk 演示视频封面](docs/images/opsdesk-demo-cover.png)](docs/demo/opsdesk-demo.mp4)

- 视频：[docs/demo/opsdesk-demo.mp4](docs/demo/opsdesk-demo.mp4)（1280×720，约 4 分 29 秒，rich 档真实应用画面 + 中文字幕/旁白；分镜与旁白见 [docs/opsdesk-demo-script.md](docs/opsdesk-demo-script.md)）
- 架构与数据流：[docs/architecture.md](docs/architecture.md)
- 业务与规则：[docs/business-analysis.md](docs/business-analysis.md)、[docs/dataverse-prototype.md](docs/dataverse-prototype.md)
- 面试讲法与 20 问：[docs/interview-guide.md](docs/interview-guide.md)

## 快速开始（OpsDesk）

### 方式零：一键启动（日常使用 / 面试演示）

根目录新增两个双击即可运行的启动器：

- **`start-opsdesk.cmd`**：构建前端（首次自动 `npm ci`）→ 构建 API → 在独立 PowerShell 窗口启动 API（窗口标题 `OpsDesk API - close this window to stop`）→ 等 `/health` → 自动打开默认浏览器的 `/app/`。数据保存在 `%LOCALAPPDATA%\OpsDesk\opsdesk.db`，多次启动保留数据；**关闭 OpsDesk API 窗口即停止服务**。
- **`start-opsdesk-demo.cmd`**：同上，但会 `-Fresh -RichDemo`：每次重置本地 OpsDesk DB，直接启动 **v1.1 丰富演示档**（8 个多角色/多部门账号 + 24 条跨部门工单），适合面试演示/复现；想跑 base 8 条基线请用 `scripts\start-opsdesk.ps1 -Fresh` 或下方 `run-local-demo.ps1`。

```powershell
# 命令行等价（可选参数）
powershell -ExecutionPolicy Bypass -File scripts\start-opsdesk.ps1 -NoBrowser -Port 18090
powershell -ExecutionPolicy Bypass -File scripts\start-opsdesk.ps1 -Fresh                 # 重置数据（base 档 8 条）
powershell -ExecutionPolicy Bypass -File scripts\start-opsdesk.ps1 -Fresh -RichDemo      # 重置数据（rich 档 24 条）
powershell -ExecutionPolicy Bypass -File scripts\start-opsdesk.ps1 -SkipWebBuild         # 只起 API + /demo.html 保底
```

> 一键启动只负责“起服务 + 打开页面”，**不会**触发 PAD 或执行对账；完整 PAD 闭环请用下方方式一（会导出 `exports\opsdesk-tickets.csv` 并校验）。演示账号为多角色/多部门 8 个账号（`admin`、`admin2`、`engineer`、`engineer2`、`engineer3`、`employee`、`employee2`、`employee3`，仅本地演示；完整表格见下方「开发账号」）；JWT 密钥每次启动临时生成、不落盘，重启后需重新登录。

### 方式一：完整演示 + 实时导出（推荐验收/PAD 闭环，自动生成临时 JWT 密钥）

脚本共 **6 步**：STEP 1/6 **自动构建新版前端**（`apps\opsdesk-web`；缺 `node_modules` 时先 `npm ci`）→ STEP 2/6 构建 API → STEP 3/6 空库迁移启动 API（默认 `Seed__DemoProfile=base`，`-RichDemo` 为 `rich`）→ STEP 4/6 检查 `/demo.html` 与 `/app/` 均 200 → STEP 5/6 基础档：admin 登录 JWT 对账 PASS（`1,5,7`）；丰富档：`verify-rich-demo.ps1` 校验 8 个账号的角色范围与 24 条工单分布（`MULTI_ROLE: PASS`）→ STEP 6/6 导出 `exports\opsdesk-tickets.csv`（base 8 行 / rich 24 行，固定 10 列）并打印地址与下一步；默认导出后停止 API（PAD 只读文件），`-KeepRunning` 保留 API。干净克隆后直接运行即可看到新版前端 `/app/`；无 Node 环境可加 `-SkipWebBuild` 使用 `/demo.html` 保底。

```powershell
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -KeepRunning
# 丰富演示档（多角色/多部门，24 条工单 + 8 个演示账号；推荐面试/作品演示时使用）
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -RichDemo -KeepRunning
# 浏览器打开 http://127.0.0.1:18090/app/ （新版 Web 前端，脚本已自动构建）
# 或旧版保底 http://127.0.0.1:18090/demo.html ，用 admin / Admin#123 登录
# 然后在 Power Automate Desktop 手动运行 TicketDailyReport 与 HighPriorityOpenTickets_Live（读 exports\opsdesk-tickets.csv），
# 最后运行：powershell -ExecutionPolicy Bypass -File scripts\verify-pad-live.ps1
```

> 需要 .NET 10 SDK 与 Node 24/npm（构建新版前端；`-SkipWebBuild` 可跳过）。PAD 是桌面 GUI 流，由人手动运行；`run-local-demo.ps1` 不触发 PAD，只负责构建、起 API、对账与导出；`verify-pad-live.ps1` 自动验收导出/日报/高优先级/归档。**`-RichDemo` 用于 UI/多角色演示**：它会把导出变成 24 行，且当前演示视频与前端截图采用 rich 档；**PAD 校验 `verify-pad-live.ps1`、PAD 样例/输出仍固定使用 base 8 条基线**，需要走 PAD 闭环时请不要加 `-RichDemo`，并先运行默认脚本重新生成 base 导出。详见 [docs/opsdesk-pad-e2e.md](docs/opsdesk-pad-e2e.md)。

### 方式二：手动运行

```powershell
# 0. 构建新版前端（产物到 src\OpsDesk.Api\wwwroot\app，gitignore；或直接用上面的 run-local-demo.ps1 自动构建）
cd apps\opsdesk-web; npm ci; npm run build; cd ..\..

# 1. 配置 JWT 签名密钥（至少 32 个字符，User Secrets 仅本机生效；禁止提交真实密钥）
dotnet user-secrets init --project src/OpsDesk.Api
dotnet user-secrets set "Jwt:SigningKey" "<请替换为随机长密钥>" --project src/OpsDesk.Api
# 也可用环境变量：$env:Jwt__SigningKey = "<随机长密钥>"

# 2. 启动（http://localhost:18090，自动 Database.Migrate + 种子）
dotnet run --project src/OpsDesk.Api --launch-profile http
# 3. 打开新版前端 http://localhost:18090/app/ 或保底工作台 http://localhost:18090/demo.html 登录；/health 与 /api/auth/login 匿名可访问
```

**认证契约（Week19 起）**：`POST /api/auth/login`（请求 `{ "username": "admin", "password": "..." }`，用户名即 `EmployeeNo`）返回 `{ accessToken, tokenType: "Bearer", expiresAt, user }`；**所有 `/api/*`（除登录）必须携带 `Authorization: Bearer <token>`**，`X-Demo-User` 演示头已移除；`/health`、`/demo.html`、`/` 匿名。

### 开发账号（仅本地演示；口令由 PBKDF2 哈希保存）

| 用户名（EmployeeNo） | 口令 | 角色 | 部门 | 可见工单（base 8 条） | 可见工单（rich 24 条） |
| --- | --- | --- | --- | --- | --- |
| employee（张伟） | Employee#123 | Employee | Production | 4 | 10 |
| employee2（孙丽） | Employee2#123 | Employee | Logistics | 0（空态） | 5 |
| employee3（周杰） | Employee3#123 | Employee | Facility | 0（空态） | 5 |
| engineer（李强） | Engineer#123 | Engineer | Facility | 2 | 5 |
| engineer2（陈静） | Engineer2#123 | Engineer | Production | 3 | 7 |
| engineer3（刘洋） | Engineer3#123 | Engineer | Logistics | 0（空态） | 4 |
| admin（王敏） | Admin#123 | Admin | Facility | 8 | 24 |
| admin2（赵磊） | Admin2#123 | Admin | Production | 8 | 24 |

登录页 `/app/#/login` 会把这 8 个账号做成多角色/多部门按钮（点击即填入），方便直接切换不同管理员、工程师、员工视角；登录限流在本地演示脚本中显式调到 100 次/分钟（默认仍是 5 次/分钟），避免快速切换账号被 429 拦住。

### 丰富演示档（`-RichDemo`：多角色 · 多部门 · 24 条工单）

- 基础档（默认，`Seed__DemoProfile=base`）：8 个演示账号 + 8 条与样例 CSV 对齐的工单（`#1–#8`）；保持 PAD 对账（`1,5,7`）、PAD 样例/输出与 E2E 30 checks 的稳定基线不变；当前演示视频与前端截图使用 rich 档。
- 丰富档（`run-local-demo.ps1 -RichDemo` 或 `Seed__DemoProfile=rich`；`start-opsdesk-demo.cmd` 默认）：在 `#1–#8` 之上追加 `#9–#24` 共 16 条跨部门工单，**合计 24 条**：Open 10 / InProgress 6 / Closed 8；High 12 / Medium 7 / Low 5；部门 Facility 9 / Production 10 / Logistics 5；审批 Pending 6（`#1/#5/#7/#9/#14/#16`）、Approved 4（`#10/#13/#18/#23`）、Rejected 1（`#20`，可用于演示重新发起审批）。
- 校验：`scripts/verify-rich-demo.ps1`（由 `run-local-demo.ps1 -RichDemo` 自动调用）按 JWT 逐账号核对角色范围（如 `engineer2` 只看到 Production 未闭环 `#1/#5/#7/#14/#15/#16/#17`、`employee2` 只看到 Logistics 自己的 `#20–#24`）并输出 `MULTI_ROLE: PASS`；`tests/OpsDesk.Tests/RichDemoSeedTests.cs` 离线覆盖种子分布、幂等与 API 权限。
- 边界：丰富档只改变演示数据，不绕过任何业务规则（High+未闭环仍按审批状态拦截关闭）；它不改变导出契约列结构，但行数变为 24 行，因此 **`verify-pad-live.ps1` 与 PAD 样例/输出仍对应 base 8 条基线**；**4 分 29 秒演示视频和 15 张前端截图已更新为 rich 档**（PAD 段落在视频中明确标注 base）。rich 导出样例见 [samples/opsdesk/opsdesk-tickets-rich-24.csv](samples/opsdesk/opsdesk-tickets-rich-24.csv)（不用于 PAD 校验）。

### 工作台（登录后，Week20 产品化）

`/demo.html` 为原生单文件静态页（无框架/CDN）：登录框 → JWT 存 `sessionStorage` → 所有请求带 `Authorization: Bearer` → 退出清空。顶部仪表概览（High + 未闭环 `#1/#5/#7`、需审批 3、当前身份可见工单 8/4/2、角色范围）；保留审批通过/驳回、关闭、重开、重新发起审批与 409 子错误码展示；Employee 仅见自己 4 条且操作按钮禁用并说明原因；Admin 列表右上角可「导出 CSV」；401 过期自动清会话回登录页。

| admin 仪表概览 + 列表 + 详情 | 关闭 Pending → 409 approval_pending | employee 视角（4 条、按钮禁用、无导出） |
| --- | --- | --- |
| ![admin 工作台](docs/images/opsdesk-admin-dashboard.png) | ![409 approval_pending](docs/images/opsdesk-approval-409.png) | ![employee 视角](docs/images/opsdesk-employee-view.png) |

### 新版 Web 前端（Week23，`apps/opsdesk-web` → `/app/`）

复用 `teams-app/tab` 的 React 19 + TypeScript + Vite 8 + Fluent UI 9 技术栈，独立应用 `apps/opsdesk-web`，构建产物由 `OpsDesk.Api` 同源托管在 `/app/`（hash 路由；`/app` → `/app/` 重定向；`/demo.html` 保留为保底）。页面：登录、App Shell（响应式侧栏/当前用户与角色/退出）、Dashboard（KPI + 状态/优先级分布 + 近期工单 + 待审批队列）、工单列表（筛选/排序/分页/移动卡片/空态错态）、工单详情（审批/关闭/重开/重新发起/409 中文可读 + 确认弹窗 + 禁用原因）、审批队列（Admin，带意见通过/驳回后自动刷新）、导出与报表（CSV 导出、High+未闭环、PAD 三步演示）。详见 [docs/opsdesk-web.md](docs/opsdesk-web.md)。

```powershell
# 1) 构建前端 → src\OpsDesk.Api\wwwroot\app（产物已 gitignore）
#    注意：run-local-demo.ps1 的 STEP 1/6 会自动完成 npm ci（缺依赖时）+ npm run build；这里展示手动方式
cd apps\opsdesk-web
npm ci
npm run build

# 2) 启动 API（或 run-local-demo.ps1 -KeepRunning）后访问 http://127.0.0.1:18090/app/
# 开发模式：API 起在 18090，Vite 5174 代理 /api、/health → http://127.0.0.1:18090/app/
npm run dev

# 3) 一键 E2E（Playwright + 本机 Edge，30 checks：登录→Dashboard→409→审批→关闭→重开→导出→审批队列→390px→角色）
#    注意：E2E 固定使用 base 档 8 条；如把 -ScreenshotDir 指到 docs\images 会覆盖当前 15 张 rich 截图，建议用临时目录
powershell -ExecutionPolicy Bypass -File scripts\run-web-e2e.ps1 -ScreenshotDir .tmp\e2e-shots
```

| 登录（8 个演示账号） | admin2 仪表盘（rich：8/6/24/8） | 工单列表（rich 24 条） |
| --- | --- | --- |
| ![登录](docs/images/opsdesk-web-login.png) | ![仪表盘](docs/images/opsdesk-web-dashboard.png) | ![工单列表](docs/images/opsdesk-web-tickets.png) |

| #14 详情（Pending） | 关闭被 409 拦截 | 关闭成功 |
| --- | --- | --- |
| ![详情](docs/images/opsdesk-web-ticket-detail.png) | ![409](docs/images/opsdesk-web-approval-409.png) | ![关闭](docs/images/opsdesk-web-ticket-closed.png) |

| 重开 High 新建 Pending | 已驳回的 #20（可重新发起） | 导出与报表（24 行） |
| --- | --- | --- |
| ![重开](docs/images/opsdesk-web-ticket-reopened.png) | ![已驳回](docs/images/opsdesk-web-ticket-rejected.png) | ![报表](docs/images/opsdesk-web-reports.png) |

| 审批队列（rich 6 条） | engineer2 视角（7 条只读） | employee2 视角（5 条，无审批队列） |
| --- | --- | --- |
| ![审批队列](docs/images/opsdesk-web-approvals.png) | ![engineer2](docs/images/opsdesk-web-role-engineer2.png) | ![employee2](docs/images/opsdesk-web-role-employee2.png) |

| employee2 工单列表（5 条） | 390px 仪表盘 | 390px 工单 |
| --- | --- | --- |
| ![employee2 工单](docs/images/opsdesk-web-role-employee2-tickets.png) | ![移动端仪表盘](docs/images/opsdesk-web-mobile-dashboard.png) | ![移动端工单](docs/images/opsdesk-web-mobile-tickets.png) |

> 以上 15 张前端截图均为 **v1.1 rich 档（8 账号 / 24 工单）**；PAD 实时流截图与输出保持 base 8 条基线。明确不做：深色模式、国际化、拖拽看板、复杂动画、假数据图表、通知中心、移动 App、SSO/Entra、聊天/Copilot。

### OpenAPI / Scalar 与 CSV 导出（Week20）

- OpenAPI JSON：`GET http://localhost:18090/openapi/v1.json`（匿名；声明 `Bearer` JWT securityScheme/securityRequirement）；Scalar UI：`http://localhost:18090/scalar/v1`（匿名，本地/演示用；在 Authorize 中填入登录返回的 token 调试）。
- **Week22 安全开关**：`OpenApi__Enabled` 控制文档/UI；Development 默认开启，**Production 默认关闭（404）**，本地 compose / `run-local-demo.ps1` 显式开启并注明仅演示。`Seed__DemoUsers` 控制演示种子账号：Development 默认写入，**Production 默认不写入**（不会自动创建 `admin/Admin#123`），仅显式 `Seed__DemoUsers=true` 才写入；`Seed__DemoProfile=rich` 追加丰富演示档（24 条工单）。`POST /api/auth/login` 默认按 IP 限流 5 次/分钟（`Auth__LoginRateLimit__PermitLimit` 可配置；本地演示脚本设 100 以支持 8 账号切换），超限 429 ProblemDetails `rate_limited`。详见 [docs/opsdesk-ops.md](docs/opsdesk-ops.md)。
- CSV 导出（仅 Admin）：`GET /api/exports/tickets.csv`，可选 `status` / `priority` / `department` 过滤；返回 `text/csv; charset=utf-8`（UTF-8 BOM），表头固定：
  `ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired`；`Content-Disposition: attachment; filename="opsdesk-tickets-<yyyyMMdd>.csv"`。字段 ↔ KPI / PAD 映射见 [docs/business-analysis.md](docs/business-analysis.md) §6.1。

```powershell
# 登录拿 token → 导出 CSV（按需加 ?priority=High&status=Open 等过滤）
$token = (Invoke-RestMethod -Method Post -Uri http://localhost:18090/api/auth/login -ContentType 'application/json' `
  -Body '{"username":"admin","password":"Admin#123"}').accessToken
Invoke-WebRequest -Uri 'http://localhost:18090/api/exports/tickets.csv?priority=High' `
  -Headers @{ Authorization = "Bearer $token" } -OutFile opsdesk-tickets.csv
```

### OpsDesk ↔ PAD 实时导出（Week21）

- `scripts/export-opsdesk-tickets.ps1`：admin 登录拿 JWT → `GET /api/exports/tickets.csv` → 保存 `exports\opsdesk-tickets.csv`（UTF-8 BOM，10 列 / 8 行；`exports/` 为生成物已在 `.gitignore` 忽略，不写入密钥）。
- PAD 流：`TicketDailyReport` 第 1 个 CSV 读取改读该导出（输出仍 6/2/2/2/3/5 + 6 行明细）；`HighPriorityOpenTickets_Live`（Week21 CSV 版）读同一导出并输出 3 行（`1,5,7`）+ 归档 `archive\opsdesk-tickets-2026-12-13.csv`；旧 Excel 流保留为 v1 历史证据。
- `scripts/verify-pad-live.ps1`：自动校验导出 10 列/8 行、日报 6/2/2/2/3/5 + 6 行（#2/#4/#5/#6/#7/#8）、高优先级 10 列/3 行（1,5,7）、归档存在；输出 `PAD_LIVE: PASS`。
- 截图：[PAD 日报流读实时导出](docs/images/opsdesk-pad-daily-live.png)、[PAD 高优先级 CSV 流](docs/images/opsdesk-pad-high-live.png)。

### Docker 容器（Week22，本地演示）

```powershell
# 必须提供至少 32 个字符的随机 JWT 密钥（不落仓库）
$env:JWT_SIGNING_KEY = -join ((1..48) | ForEach-Object { '{0:x}' -f (Get-Random -Max 16) })
docker compose -f docker-compose.opsdesk.yml up -d --build
# 等待 healthy：docker compose -f docker-compose.opsdesk.yml ps
# 新版前端 http://localhost:18090/app/ ；旧版保底 http://localhost:18090/demo.html （admin / Admin#123，仅本地演示种子）
# 导出/持久化/重置/安全边界见 docs/opsdesk-ops.md
docker compose -f docker-compose.opsdesk.yml down      # 停止，保留命名卷 opsdesk-data
docker compose -f docker-compose.opsdesk.yml down -v   # 清空数据卷（下次启动重新种子）
```

> `Dockerfile.opsdesk` + `docker-compose.opsdesk.yml`（非 root、healthcheck、SQLite 数据卷 `/app/data`、`JWT_SIGNING_KEY` 必填）；不改动既有 Maintenance.Api 的 `Dockerfile` / `docker-compose.yml`。compose 显式 `Seed__DemoUsers=true` / `OpenApi__Enabled=true` **仅限本地演示**，生产默认关闭。本机未安装 Docker，容器构建/健康/重启持久化由 CI `OpsDesk Docker Build / Smoke` job 验证。

### 测试与 CI（当前仓库状态）

```powershell
# 核心（OpsDesk）测试：108 个（含登录/401/403/角色/工作台/导出/OpenAPI/种子与文档开关/限流/事务原子性/新版前端静态路由/丰富演示档多角色）
dotnet test tests/OpsDesk.Tests -c Release

# 全解决方案（OpsDesk 108 + Maintenance.Api 70 + GraphDemo 12 + TicketBot 34 = 224）
dotnet test DotNetM365Learning.sln -c Release
```

- `tests/OpsDesk.Tests`：**108/108**（Model 2 + TicketService 41 + Api 20 + Auth 14 + Export 8 + OpsHardening 9 + Migration 1 + Reliability 9 + PadCsv 1 + RichDemoSeed 3）。
- CI 位于 `.github/workflows/ci.yml`：Build/Test/Coverage、Teams Tab Build、**OpsDesk Web Build**（`npm ci` + `npm run build` + 上传 `wwwroot/app`）、OpsDesk Docker Build/Smoke（含 `/app/` 静态壳冒烟）、Docker Build/Health Smoke 五个 job；包含 OpsDesk API 离线测试步骤与 PAD CSV 对账测试；PAD 桌面 GUI 与浏览器 E2E 不进 CI（E2E 由 `scripts/run-web-e2e.ps1` 本机执行）。

## 项目结构

```
src/OpsDesk.Api/         OpsDesk 核心：Minimal API + EF Core SQLite 迁移 + JWT/PBKDF2 + wwwroot/demo.html 保底工作台 + wwwroot/app（新版前端构建产物，gitignore）
  Security/              JwtOptions / JwtTokenService / Pbkdf2PasswordHasher
  Services/              TicketService（业务规则+导出查询）+ AuthService（登录）
  Data/                  EF Core 迁移（InitialCreate + AddUserPasswordHash）+ SQLite（opsdesk.db / 容器 /app/data）
  Api/                   AuthEndpoints / TicketEndpoints / ExportEndpoints / CurrentUser
  登录限流               Program.cs 中 Rate Limiter 策略（默认 5 次/分钟/IP，超限 429；Auth__LoginRateLimit__PermitLimit 可配置，本地演示脚本设 100）
  静态托管               /app 精确路径重定向 + UseDefaultFiles/UseStaticFiles（/demo.html 保底）
apps/opsdesk-web/        新版 Web 前端（Week23）：React 19 + TS + Vite 8 + Fluent UI 9；构建到 src/OpsDesk.Api/wwwroot/app；e2e Playwright 脚本
Dockerfile.opsdesk + docker-compose.opsdesk.yml  OpsDesk 本地演示容器（node 构建前端 → sdk 发布 → 非 root runtime / healthcheck / 数据卷）
tests/OpsDesk.Tests/     OpsDesk 测试 108 个（业务/认证/迁移/并发/工作台/导出/OpenAPI/开关/限流/原子性/PAD 对账/前端静态路由/丰富演示档多角色）
docs/adr/                ADR 0001（核心选择）、0002（JWT/种子）、0003（PAD 导出契约）、0004（本地优先/Docker/安全默认）
docs/architecture.md     架构说明（架构图/数据流/状态机/安全/一致性/部署/测试策略/边界）
docs/business-analysis.md 业务分析（干系人/AS-IS→TO-BE/规则/KPI/非功能/导出字段映射）
docs/opsdesk-ops.md      运维与安全边界（本地 vs Docker、环境变量、数据卷/重置、限流、事务审计）
docs/opsdesk-web.md      新版 Web 前端（技术栈、目录、路由页面、认证、状态、E2E、构建集成、边界）
docs/opsdesk-demo-script.md 演示脚本与视频分镜/旁白
docs/interview-guide.md  面试讲法（30 秒/2 分钟/5 分钟）、20 问、边界、Tenant Sprint、简历 bullet
docs/demo/opsdesk-demo.mp4 演示视频（v1.1 rich 版，约 4 分 29 秒，真实应用画面 + 字幕/旁白）
docs/images/             真实截图（新版前端 15 张 rich 档、PAD 实时流、v0 历史截图等）
scripts/                 run-local-demo.ps1、run-web-e2e.ps1、export-opsdesk-tickets.ps1、verify-pad-live.ps1、verify-pad-high-open.ps1、覆盖率门禁、Teams 打包脚本
src/Maintenance.Api/     v0 历史版本（JWT/OpenAPI/Docker/Teams 预研参考，不参与 OpsDesk 主流程）
src/GraphDemo/           v0 M365 预研（Graph mock 测试）
tools/TicketBot/         v0 Teams Bot（Agents SDK，本地 Playground）
teams-app/               v0 Teams Tab / manifest
```

## 附录：v0 历史版本 —— Maintenance.Api / Teams / Graph / SharePoint（非最终核心）

> 以下内容为 v0 历史版本与 M365 预研，保留用于参考、面试附录与历史作品说明；不参与 OpsDesk 主流程，无 M365 租户依赖。Maintenance.Api 的 JWT/PBKDF2/AuthService 思路已在 OpsDesk 中复用。

## 技术栈（Maintenance.Api v0）

- .NET 10 / ASP.NET Core Minimal API
- EF Core 10.0.15 + SQLite（部署时可切换 SQL Server）
- JWT Bearer 认证 + 基于角色的授权
- OpenAPI + Scalar
- PBKDF2-HMACSHA256 密码哈希

## 快速开始（Maintenance.Api v0）

```powershell
# 1. 还原依赖
dotnet restore

# 2. 配置 JWT 签名密钥（至少 32 个字符，User Secrets 仅本机生效）
dotnet user-secrets init --project src/Maintenance.Api
dotnet user-secrets set "Jwt:SigningKey" "<请替换为随机长密钥>" --project src/Maintenance.Api

# 生产/CI 也可使用环境变量
# $env:Jwt__SigningKey = "<随机长密钥>"

# 3. 启动（默认 Development，自动迁移并写入种子数据）
dotnet run --project src/Maintenance.Api

# Scalar 文档：http://localhost:18080/scalar/v1
# OpenAPI JSON：http://localhost:18080/openapi/v1.json
```

> 密钥优先级：环境变量 `Jwt__SigningKey` > User Secrets > appsettings（appsettings 中留空，禁止提交真实密钥）。

## 运行与健康检查

```powershell
# Development：自动迁移、种子工单与 3 个测试账号，Scalar / OpenAPI / Dev 端点可用
dotnet run --project src/Maintenance.Api

# Production：不写入测试账号，需配置 Bootstrap 管理员（或显式 Seed__DemoUsers=true）
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:Bootstrap__AdminUsername = "admin"
$env:Bootstrap__AdminPassword = "<至少12个字符>"
dotnet run --project src/Maintenance.Api
```

| 端点 | 说明 | 成功响应 |
| --- | --- | --- |
| `/health` | 存活检查，不依赖数据库 | 200 `Healthy` |
| `/health/ready` | 就绪检查，数据库可连接 | 200；数据库不可连接时 503 |

关键配置开关：

| 配置键 | 默认 | 说明 |
| --- | --- | --- |
| `Seed:DemoUsers` | Development=true，其他=false | 是否写入 employee / engineer / admin 测试账号 |
| `HttpsRedirection:Enabled` | true | 反向代理已终止 TLS 时可关闭 |
| `ForwardedHeaders:Enabled` | false | 仅在可信反向代理后开启，避免伪造 `X-Forwarded-For` 绕过限流 |

## 开发测试账号（Development 或显式 `Seed:DemoUsers=true` 时写入）

| 用户名 | 密码 | 角色 |
| --- | --- | --- |
| employee | Employee#123 | Employee |
| engineer | Engineer#123 | Engineer |
| admin | Admin#123 | Admin |

## 权限矩阵

| 端点 | 匿名 | Employee | Engineer | Admin |
| --- | --- | --- | --- | --- |
| POST /api/auth/login | ✅ | ✅ | ✅ | ✅ |
| GET /api/tickets（含历史） | 401 | ✅ | ✅ | ✅ |
| POST /api/tickets | 401 | ✅ | ✅ | ✅ |
| PUT /api/tickets/{id} | 401 | 403 | ✅ | ✅ |
| POST /api/tickets/{id}/close | 401 | 403 | 403 | ✅ |

认证失败返回 401（带 `WWW-Authenticate: Bearer`），权限不足返回 403，均为 `application/problem+json` 的 ProblemDetails，并携带 `traceId`。

## API 一览

| 方法 | 路径 | 说明 | 授权 |
| --- | --- | --- | --- |
| POST | `/api/auth/login` | 用户名密码换取 JWT | 匿名（默认限流 5 次/分钟/IP，可配置） |
| GET | `/api/tickets` | 分页 + status/keyword 筛选 | 登录用户 |
| GET | `/api/tickets/{id}` | 工单详情 | 登录用户 |
| GET | `/api/tickets/{id}/history` | 状态历史 | 登录用户 |
| POST | `/api/tickets` | 创建工单 | 登录用户 |
| PUT | `/api/tickets/{id}` | 更新工单 | Engineer / Admin |
| POST | `/api/tickets/{id}/close` | 关闭工单（写状态历史） | Admin |
| POST | `/api/dev/seed?count=` | 批量压测数据 | 仅 Development，需 Admin |

## 安全加固

- **密码哈希**：PBKDF2-HMACSHA256，随机 16 字节盐、10 万次迭代、32 字节密钥，固定时间比较。
- **JWT**：HS256，校验 issuer / audience / 签名 / 有效期（默认 60 分钟，时钟偏移 30 秒）。
- **角色授权**：策略 `EngineerOrAdmin`、`AdminOnly` 统一在 Program 注册。
- **登录限流**：按 IP 固定窗口，默认每分钟 5 次（`Auth__LoginRateLimit__PermitLimit` 可配置；本地演示脚本为多账号切换显式设 100，默认不变），超限返回 `429 ProblemDetails` + `Retry-After`。
- **CORS**：`Cors:AllowedOrigins` 白名单，仅允许配置的来源携带任意头/方法。
- **安全响应头**：`X-Content-Type-Options`、`X-Frame-Options: DENY`、`Referrer-Policy`、`Permissions-Policy`、`COOP/CORP`，API 响应启用严格 CSP。
- **隐藏技术栈**：Kestrel `AddServerHeader = false`。
- **生产 HSTS**：非 Development 环境启用 `UseHsts()`；HTTPS 重定向由 `HttpsRedirection:Enabled` 控制（默认开启，反向代理已终止 TLS 时可关闭）。
- **统一错误**：ProblemDetails（400/401/403/404/409/429/500），媒体类型统一为 `application/problem+json`，并附带 `X-Trace-Id` 与结构化日志。
- **密钥管理**：签名密钥不进入仓库，使用 User Secrets 或 `Jwt__SigningKey`。

## 数据库与迁移

```powershell
dotnet ef migrations add <名称> --project src/Maintenance.Api --output-dir Data/Migrations
dotnet ef database update --project src/Maintenance.Api
dotnet ef migrations bundle --project src/Maintenance.Api --output efbundle.exe
```

`maintenance.db`、`efbundle*` 已在 `.gitignore` 中忽略。

## 容器运行（Docker Compose）

```bash
cp .env.example .env    # 填入 JWT_SIGNING_KEY（至少 32 个字符，必填）
docker compose up -d --build

docker compose ps       # STATUS 应为 Up (healthy)
curl -f http://localhost:18080/health
curl -f http://localhost:18080/health/ready
```

- 镜像以非 root 用户 `app` 运行，内置 `HEALTHCHECK`
- compose 以 `Production` 启动：`/api/dev/*`、`/scalar/v1` 不可用，HSTS 生效
- 本地验收通过 `Seed__DemoUsers=true` 仍写入 3 个测试账号；云端必须设为 `false`
- 从旧版 root 容器升级时，命名卷属主仍是 root，需一次性重建：`docker compose down -v && docker compose up -d --build`

## 验收清单（14 项）

| # | 场景 | 期望 |
| --- | --- | --- |
| 1 | employee 登录 | 200 + accessToken |
| 2 | engineer 登录 | 200 + accessToken |
| 3 | admin 登录 | 200 + accessToken |
| 4 | 错误密码登录 | 401 |
| 5 | 匿名 GET /api/tickets | 401 |
| 6 | employee GET /api/tickets | 200 |
| 7 | 匿名 GET /api/tickets/3/history | 401 |
| 8 | employee GET /api/tickets/3/history | 200 |
| 9 | 匿名 POST /api/tickets | 401 |
| 10 | employee POST /api/tickets | 201 |
| 11 | employee PUT /api/tickets/1 | 403 |
| 12 | engineer PUT /api/tickets/1 | 200 |
| 13 | engineer POST /api/tickets/2/close | 403 |
| 14 | admin POST /api/tickets/2/close | 200 |

附加检查：同一 IP 每分钟第 6 次登录返回 429；响应包含安全头且无 `Server` 头；CORS 预检仅对白名单来源返回 `Access-Control-Allow-Origin`。

`.http` 文件已内置上述请求，登录后把 token 粘贴到文件顶部变量即可逐条执行。

## 测试与 CI（v0 与全解决方案参考）

- 测试项目：
  - `tests/Maintenance.Api.Tests`：70 个测试（PBKDF2 4、JWT 2、EF 工单服务 5、认证/权限矩阵 10、安全 4、健康检查 2、Production 行为 4、Graph/SharePoint mock 39）。
  - `tests/GraphDemo.Tests`：12 个 mock 测试，使用假令牌与假 HTTP Handler，不需要租户或用户。
  - `tests/TicketBot.Tests`：34 个测试（命令解析、Adaptive Card、API 客户端、回复分发、超时扫描、会话存储），全部离线。
  - `tests/OpsDesk.Tests`（OpsDesk 核心）：108 个测试（迁移、模型/种子、BR-01/02/03、部门范围、字段权限、审批生命周期、重开重新审批、乐观并发、编号并发、关闭 409 细分、`/api/users` 范围、最小 API E2E、PAD CSV 对账、JWT 登录/401/403/角色/工作台契约、Week20 的 CSV 导出 8 个与工作台产品化契约 1 个、Week22 安全开关/限流/原子性 8 个、Week23 `/app` 重定向 1 个、Week24 丰富演示档多角色 3 个与可配置限流 1 个），随 `dotnet test`/CI 自动运行。
  - 全解决方案合计 **224 个测试**。

```powershell
# 本地跑测试
dotnet test tests/Maintenance.Api.Tests
dotnet test tests/GraphDemo.Tests
dotnet test tests/TicketBot.Tests
dotnet test tests/OpsDesk.Tests -c Release

# 测试 + 覆盖率门禁（Services + Security ≥ 70%）
./scripts/check-coverage.ps1

# Teams Tab 构建（CI 同款）
cd teams-app/tab
npm ci
npm run build
```

当前覆盖率：Services 91.92%、Security 93.75%，合计 **92.52%**。

CI 位于 `.github/workflows/ci.yml`：push / PR 时自动 restore、build、test、覆盖率门禁，并上传 `maintenance-api` 发布产物与 `coverage` 报告；含 GraphDemo、TicketBot 与 OpsDesk API 的离线测试步骤；另有前端 job 执行 `npm ci` + `npm run build`，以及独立 Docker job：校验 `compose config`、构建镜像、确认容器非 root、等待 `healthy` 并冒烟请求 `/health` 与 `/health/ready`。PR 被故意改坏断言时，测试步骤会失败并阻断合并。

## 项目结构（v0 参考）

```
src/Maintenance.Api/
  Data/            AppDbContext、实体、迁移、种子
  Endpoints/       认证 / 工单 / 压测 / Graph webhook 接口
  Graph/           Graph 配置、通知接口、邮件/日历实现、重试、批处理、订阅与去重
  Infrastructure/  错误处理、TraceId、安全响应头、选项、校验过滤器
  Models/          API 契约与领域模型
  Security/        JWT、PBKDF2、角色与策略常量
  Services/        工单与认证服务
  SharePoint/      SharePoint 归档：站点/库/列表解析、HTML、文件上传
src/OpsDesk.Api/    OpsDesk 核心：真实 JWT 登录 + EF Core SQLite 迁移 + OpenAPI/Scalar + CSV 导出 + wwwroot/demo.html 工作台
src/GraphDemo/     最小 Graph 冒烟载体（delegated / application + mock 测试）
tools/TicketBot/   设备维修 Bot：Agents SDK（Echo / 工单查询 / Adaptive Card / 主动通知）
teams-app/tab/     Teams Tab：Vite + React + Fluent UI（登录 / 工单列表 / 关闭）
teams-app/manifest Teams 应用清单 + 图标；package 为打包输出
scripts/           覆盖率门禁、Teams 图标生成与打包、verify-pad-high-open.ps1、export-opsdesk-tickets.ps1、verify-pad-live.ps1、run-local-demo.ps1
```

## Microsoft 365 / Teams 集成（本地优先）

当前环境只有个人 Microsoft 账号，不满足 2026 年 M365 开发者计划（需要资格路径 + 账单账户），因此采用「本地优先」路线，不伪造租户相关结果。

| 项目 | 状态 |
| --- | --- |
| Teams CLI 3.1.0（`@microsoft/teams.cli`，命令 `teams`） | ✅ 已安装并验证 |
| Agents Playground 0.2.30 | ✅ 已安装并验证 |
| GraphDemo（认证 + Graph 连通性冒烟） | ✅ 已实现，12 个 mock 测试通过 |
| Graph 集成代码轨（邮件 / 日历 / 重试 / 批处理 / 订阅 / webhook） | ✅ 已实现，默认关闭 |
| SharePoint 归档代码轨（HTML + PDF + 附件 + 列表行 + 分片上传） | ✅ 已实现，默认关闭，真实归档待租户 |
| Teams Tab 代码轨（React + Fluent UI + 本地 API 联调） | ✅ 已实现，本地浏览器实测通过 |
| Teams manifest / 图标 / 侧载包生成 | ✅ 可生成 `maintenance-tab.zip`，真实侧载待租户 |
| Teams SSO 代码（`getAuthToken`） | ✅ 代码完成，Entra 校验与 SSO 登录待租户 |
| Ticket Bot（Agents SDK：Echo / 工单查询 / Adaptive Card） | ✅ 本地 Playground 实测通过 |
| Bot 主动通知代码（ConversationReference + 超时扫描） | ✅ 代码 + 单测，默认关闭，真实 proactive 待租户 |
| 环境核对表与租户路线 | ✅ [docs/m365-setup.md](docs/m365-setup.md) |
| Graph 权限设计（delegated / application） | ✅ [docs/graph-permissions.md](docs/graph-permissions.md) |
| Graph 集成说明（配置 / 重试 / 验收） | ✅ [docs/graph-integration.md](docs/graph-integration.md) |
| SharePoint 归档说明（权限 / 分片 / 验收） | ✅ [docs/sharepoint-archive.md](docs/sharepoint-archive.md) |
| Teams Tab 说明（本地启动 / 联调 / manifest / SSO） | ✅ [docs/teams-app.md](docs/teams-app.md) |
| Ticket Bot 说明（启动 / 命令 / 卡片 / 主动通知） | ✅ [docs/ticket-bot.md](docs/ticket-bot.md) |
| Copilot 扩展模型（声明式 agent / 技能 / MCP / 连接器 / WIQD） | ✅ [docs/copilot-plugin-model.md](docs/copilot-plugin-model.md) |
| 阶段二架构（Teams→API→Graph/SharePoint / 权限 / 安全 / Tenant Day） | ✅ [docs/stage2-architecture.md](docs/stage2-architecture.md) |
| 阶段二验收报告与复盘 | ✅ [ACCEPTANCE_STAGE2.md](ACCEPTANCE_STAGE2.md) |
| 阶段三验收报告（Power Platform 设计 + 本地原型/工作台 + 一键演示，无租户版） | ✅ [ACCEPTANCE_STAGE3.md](ACCEPTANCE_STAGE3.md) |
| 最终实战项目 Brief（方向 C：核心修订为 OpsDesk / Must-have / Stretch / Week19–24） | ✅ [FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md) |
| 演示脚本（5–8 分钟，视频待录制） | ⏸ [docs/demo-script.md](docs/demo-script.md) |
| Power Platform 全景 / 许可 / 环境 / ALM | ✅ [docs/powerplatform-fundamentals.md](docs/powerplatform-fundamentals.md) |
| Dataverse 四表模型 v2 + PAD 桌面流 | ✅ [docs/powerplatform-data-model.md](docs/powerplatform-data-model.md)（设计稿；PAD 脚本版与原生动作版均已本机实测） |
| OpsDesk 核心（v2.5：Week20 改名 OpsDesk.Api、真实 JWT/PBKDF2 登录、仪表概览工作台、OpenAPI/Scalar、CSV 导出、四表 / 部门范围 / 字段权限 / 审批生命周期 / 迁移 / 乐观并发 / 一键演示） | ✅ [docs/dataverse-prototype.md](docs/dataverse-prototype.md) |
| 核心切换 ADR（为何 OpsDesk 为核心、Maintenance.Api 降为 v0、备选与代价） | ✅ [docs/adr/0001-core-backend.md](docs/adr/0001-core-backend.md) |
| 业务分析初稿（干系人 / AS-IS→TO-BE / 角色权限 / 规则 / KPI / 非功能 / 验收与未决） | ✅ [docs/business-analysis.md](docs/business-analysis.md) |
| PAD Excel 流 v1（高优先级未闭环 → CSV + 归档，静态样例输入，保留作历史证据） | ✅ [docs/pad-excel-flow.md](docs/pad-excel-flow.md) |
| OpsDesk ↔ PAD 实时导出闭环（Week21：导出脚本、日报读实时导出、`HighPriorityOpenTickets_Live`、归档、`verify-pad-live.ps1`） | ✅ [docs/opsdesk-pad-e2e.md](docs/opsdesk-pad-e2e.md) |
| OpsDesk 运维加固（Week22：Seed/OpenAPI 开关、登录限流 429、事务原子性测试、Dockerfile.opsdesk + compose、数据卷/healthcheck/非 root） | ✅ [docs/opsdesk-ops.md](docs/opsdesk-ops.md) |
| OpsDesk 新版 Web 前端（Week23：React 19 + TS + Vite 8 + Fluent UI 9 → `/app/`；登录/仪表盘/工单列表/详情/审批队列/导出报表；E2E 30 checks + 10 张截图；CI `OpsDesk Web Build` + Docker 前端阶段） | ✅ [docs/opsdesk-web.md](docs/opsdesk-web.md) |
| OpsDesk 作品包装（Week24：`run-local-demo.ps1` 自动构建前端修复干净克隆 `/app/`；架构文档 + ADR 0002–0004；演示脚本 + 4 分 36 秒真实演示视频；面试指南 30 秒/2 分钟/5 分钟 + 20 问 + 简历 bullet） | ✅ [docs/architecture.md](docs/architecture.md) · [docs/interview-guide.md](docs/interview-guide.md) · [docs/demo/opsdesk-demo.mp4](docs/demo/opsdesk-demo.mp4) |
| OpsDesk v1.1 收尾（2026-12-24：rich 多角色演示档视频 4 分 29 秒 + 封面、15 张 rich 截图、`start-opsdesk-demo.cmd` 默认 rich、rich 导出样例、演示脚本/README/面试数字同步） | ✅ [演示视频](docs/demo/opsdesk-demo.mp4) · [演示脚本](docs/opsdesk-demo-script.md) · [rich 样例](samples/opsdesk/opsdesk-tickets-rich-24.csv) |
| PL-900 模块 1–2 笔记与自测 | ✅ [docs/pl-900-notes.md](docs/pl-900-notes.md) |
| `teams login`、应用注册、真实邮件/日历、SharePoint 归档、Teams 侧载与 SSO、真实 Bot 渠道与主动通知 | ⏸ 需 M365/Entra 租户，待补 |

Teams CLI 与本地 Playground：

```bash
teams --version        # 3.1.0；engines 要求 Node.js >= 22.12，本项目使用 Node 24.11.0
teams login            # 需要 M365 租户，当前先跳过
agentsplayground --help # Bot / Agent 调试工具，不是 Tab 宿主
```

Teams Tab 本地演示（React + Fluent UI，真实调用本地 API）：

```powershell
# 终端 1：API（18080）
dotnet run -c Release --project src/Maintenance.Api --launch-profile http

# 终端 2：Tab（5173，CORS 已放行）
cd teams-app/tab
npm install
npm run dev
```

- 浏览器打开 `http://localhost:5173`，用 `employee / Employee#123` 登录查看并创建工单，用 `admin / Admin#123` 关闭工单。
- 实测截图：[登录](docs/images/teams-tab-login.png)、[employee](docs/images/teams-tab-employee.png)、[admin](docs/images/teams-tab-admin.png)。
- manifest 与侧载包：`scripts/generate-teams-icons.ps1` + `scripts/build-teams-package.ps1` → `teams-app/package/maintenance-tab.zip`。
- 真实侧载、Teams SSO 与 Entra 配置见 [docs/teams-app.md](docs/teams-app.md)（标注「待租户」）。

Ticket Bot 本地演示（Agents Playground anonymous 模式，无需租户）：

```powershell
# 终端 2：Bot（3978）
dotnet run -c Release --project tools/TicketBot --launch-profile http

# 终端 3：Playground 指向 Bot 的 /api/messages
agentsplayground start -e http://localhost:3978/api/messages -p 56150
```

- 浏览器打开 `http://127.0.0.1:56150/`，在 Personal Chat 发 `hello`（echo）、`/help`、`/ticket 1`（工单卡片）。
- 卡片「打开工单」跳转到 Tab（`http://localhost:5173/?ticket={id}`）并高亮定位，避免打开需鉴权的 API JSON。
- 实测截图：[echo](docs/images/bot-playground-echo.png)、[工单卡片](docs/images/bot-playground-card.png)、[Tab 定位](docs/images/teams-tab-ticket-focus.png)。
- 启动细节、命令表、卡片字段与主动通知设计见 [docs/ticket-bot.md](docs/ticket-bot.md)；Copilot 扩展模型见 [docs/copilot-plugin-model.md](docs/copilot-plugin-model.md)。

GraphDemo 最小验证载体（无租户时跑 mock 测试）：

```powershell
dotnet test tests/GraphDemo.Tests

# 有租户后：
$env:GraphDemo__TenantId = "<tenant-id>"
$env:GraphDemo__ClientId = "<client-id>"
dotnet run --project src/GraphDemo -- --mode delegated --device-code

$env:GraphDemo__ClientSecret = "<client-secret>"
dotnet run --project src/GraphDemo -- --mode application
```

- `delegated`：`GET /me`，需要 `User.Read`
- `application`：`GET /users?$top=5`，需要 `User.Read.All` 与管理员同意
- 退出码：`0` 成功、`2` 配置缺失、`3` Graph 返回非 2xx

工单 Graph 通知（默认关闭，无租户时走 NoOp）：

```powershell
# 默认 Graph:Enabled=false：创建工单不会发起任何 Graph 请求
# 有租户后：
$env:Graph__Enabled = "true"
$env:Graph__TenantId = "<tenant-id>"
$env:Graph__ClientId = "<client-id>"
$env:Graph__ClientSecret = "<client-secret>"
$env:Graph__MailSenderUserId = "facility@contoso.onmicrosoft.com"
$env:Graph__MailRecipient = "ops@contoso.onmicrosoft.com"
```

- 创建工单后发送邮件（`/users/{id}/sendMail`）并创建日历事件（`/users/{id}/events`，时区 `China Standard Time`）。
- 通知失败只记 Warning，不影响工单创建。
- 429 / 503 自动重试（优先 `Retry-After`，否则指数退避）。
- `$batch`：`GraphBatchReader` 一次请求批量读取多个资源。
- 变更订阅：`GraphSubscriptionService` 创建订阅，`GraphSubscriptionHostedService` 每 5 分钟检查并续订（失败记 Warning 下一轮重试）；webhook 校验 `clientState`、按通知 id 精确去重，未配置校验串时返回 503，并受 `MaxSubscriptions` 限制。
- Webhook 校验：`POST /api/graph/webhook?validationToken=...` 原样返回 token。
- 权限、配置与租户就绪后的验收步骤见 [docs/graph-integration.md](docs/graph-integration.md)。

SharePoint 归档（默认关闭）：

```powershell
$env:Graph__Enabled = "true"
$env:SharePoint__Enabled = "true"
$env:SharePoint__SiteId = "contoso.sharepoint.com,<siteCollectionId>,<webId>"
$env:SharePoint__DriveName = "Documents"
$env:SharePoint__ListName = "TicketArchives"
```

- 关闭工单后生成 HTML + PDF 归档记录、上传附件，并写入 `TicketArchives` 列表行（TicketId / Device / ClosedBy / ClosedAt / Status / FileCount / ArchiveUrl），`FileCount` 按实际文件数动态计算。
- 小于 4 MiB 单次上传；超过走 `createUploadSession` 分片（320 KiB 倍数、`Content-Range`）。
- 同一 TicketId 已归档时跳过；重复关闭返回 409，不重复归档。
- 归档失败只记 Warning，不影响关闭结果。
- 权限（`Sites.Selected`）、分片规则与验收步骤见 [docs/sharepoint-archive.md](docs/sharepoint-archive.md)。

## Power Platform（本地轨，无租户）

当前无 M365 租户，且 Developer Plan / Dataverse for Teams 自 2026-11-15 起不再新建环境，因此本部分走「设计 + 本地 PAD + PL-900」：

- Power Platform 全景、许可分级、环境与 ALM、到期应对：[docs/powerplatform-fundamentals.md](docs/powerplatform-fundamentals.md)
- Dataverse 四表模型 v2（`mnt_Ticket` / `mnt_TicketHistory` / `mnt_User` / `mnt_Approval`，关系 / 业务规则 / 安全角色 / 审计）+ PAD 桌面流：[docs/powerplatform-data-model.md](docs/powerplatform-data-model.md)
- PL-900 模块 1–2 笔记与 20 题自测：[docs/pl-900-notes.md](docs/pl-900-notes.md)
- PAD 日报（两个版本均已本机实测，输出 6 / 2 / 2 / 2 / 3 / 5）：
  - 样例输入：[samples/powerplatform/tickets.csv](samples/powerplatform/tickets.csv)（旧样例保留）
  - 脚本版：[samples/powerplatform/generate-daily-report.ps1](samples/powerplatform/generate-daily-report.ps1) → [daily-report-2026-12-13.md](daily-report-2026-12-13.md)；截图 [docs/images/pad-flow-working.png](docs/images/pad-flow-working.png)
  - 原生动作版：流 `TicketDailyReport`（34 动作，筛选后计数 + For each + 两个 Switch + 追加写明细）；**Week21 起第 1 个 CSV 读取改读 `exports\opsdesk-tickets.csv`（OpsDesk 实时导出）**，已清断点并运行成功；截图（Week21 实时版）[docs/images/opsdesk-pad-daily-live.png](docs/images/opsdesk-pad-daily-live.png)、（Week13 样例版）[docs/images/pad-flow-native.png](docs/images/pad-flow-native.png)
- PAD 高优先级流：
  - **v2（Week21 主流程）`HighPriorityOpenTickets_Live`**：读 `exports\opsdesk-tickets.csv` → 筛 High 且未闭环 → 输出 [high-priority-open-2026-12-13.csv](high-priority-open-2026-12-13.csv)（10 列，3 行 #1/#5/#7）+ 归档 `archive\opsdesk-tickets-2026-12-13.csv`；截图 [docs/images/opsdesk-pad-high-live.png](docs/images/opsdesk-pad-high-live.png)；详见 [docs/opsdesk-pad-e2e.md](docs/opsdesk-pad-e2e.md)
  - v1（Week14 历史证据，保留）`HighPriorityOpenTickets`：读 `samples/powerplatform/tickets.xlsx` → 3 行 CSV + `archive\tickets-2026-12-13.xlsx`；见 [docs/pad-excel-flow.md](docs/pad-excel-flow.md)
- 一键启动本地演示（API + Tab + Bot + Playground）：`scripts/start-demo.ps1` / `scripts/start-demo.cmd`。

### OpsDesk 核心（v2.5，Week20 命名产品化 + Week21 PAD 实时 + Week22 运维加固 + Week23 新版 Web 前端 + Week24 作品包装）

`src/OpsDesk.Api`（Minimal API，Week20 由 `src/DataversePrototype` 改名）+ `tests/OpsDesk.Tests`（xUnit，108 个测试）+ `apps/opsdesk-web`（新版 Web 前端）+ 作品文档/视频（架构、4 篇 ADR、演示脚本与视频、面试指南），在规则 v2.4 基础上统一品牌/路径，并补齐工作台仪表概览、OpenAPI/Scalar、CSV 导出、PAD 实时闭环、Week22 安全/运维加固、Week23 产品化前端、Week24 作品化与丰富演示档：

```powershell
# 一键演示（STEP 1/6 自动构建新版前端；自动生成临时 JWT 密钥；显式 Seed__DemoUsers=true/OpenApi__Enabled=true 仅本地演示；
# 含 STEP 6/6 实时导出 exports\opsdesk-tickets.csv；默认退出清理 API，-KeepRunning 保留；-SkipWebBuild 跳过前端构建）
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -KeepRunning
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -RichDemo -KeepRunning

# 手动运行前需配置 Jwt__SigningKey（见顶部「快速开始（OpsDesk）」）
dotnet run --project src/OpsDesk.Api --launch-profile http

# 容器本地演示（需 JWT_SIGNING_KEY）
docker compose -f docker-compose.opsdesk.yml up -d --build

# 核心测试（108 个）
dotnet test tests/OpsDesk.Tests -c Release

# 新版前端构建（产物到 wwwroot/app，gitignore）与 E2E（30 checks）
cd apps\opsdesk-web; npm ci; npm run build; cd ..\..
powershell -ExecutionPolicy Bypass -File scripts\run-web-e2e.ps1

# PAD ↔ API 对账（需 Bearer 登录；脚本默认 admin / Admin#123，先启动 API）
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-high-open.ps1

# 单独导出实时 CSV（API 已运行）与 Week21 闭环验收
powershell -ExecutionPolicy Bypass -File scripts/export-opsdesk-tickets.ps1
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-live.ps1
```

- 四表 `mnt_User`（含 `mnt_PasswordHash`）/ `mnt_Ticket` / `mnt_TicketHistory` / `mnt_Approval`；两个 User→Ticket 外键（Restrict / SetNull 近似）。
- v2.4（Week19）：`POST /api/auth/login`（`EmployeeNo` + 密码 → JWT），所有 `/api/*` 需 Bearer，`X-Demo-User` 已移除；`/demo.html` 登录框、token 存 `sessionStorage`、请求带 `Authorization: Bearer`；迁移新增 `AddUserPasswordHash`。
- v2.5（Week20）：目录/项目/命名空间统一为 `src/OpsDesk.Api` + `tests/OpsDesk.Tests`，数据库文件 `opsdesk.db`（旧 `Maintenance.Api` 未改）；工作台新增仪表概览（High 未闭环/需审批/可见工单/角色范围）、角色操作说明、Admin「导出 CSV」与 401 过期提示；`/openapi/v1.json` + `/scalar/v1`（声明 Bearer 安全方案）；新增 `GET /api/exports/tickets.csv`（仅 Admin，10 列固定表头，UTF-8 BOM，`status`/`priority`/`department` 过滤）。新截图：[admin 仪表](docs/images/opsdesk-admin-dashboard.png)、[409 approval_pending](docs/images/opsdesk-approval-409.png)、[employee 视角](docs/images/opsdesk-employee-view.png)。
- v2.1 规则：部门/BU 范围（Employee 只看自己；Engineer 只看本部门 Open/InProgress；Admin 全部，列表/详情/历史/审批/写操作一致）；Employee 只能改自己未关闭工单的 Title/Device，改 Priority → 403；High 工单 `Pending` / `Rejected` 禁止关闭（409），`Approved` 才能关闭，Admin 可重发 `Rejected` 审批；Admin 将 High 降级为 Medium/Low 时清 `ApprovalRequired`、取消 `Pending`（`Cancelled`）并写历史。
- v2.2 规则：Admin 重开 High 时清 `ClosedAt`、置 `ApprovalRequired=true`、新建 `Pending` 并写历史（旧审批留作审计，再次关闭 409，审批通过后可关闭）；重开 Medium/Low 不需审批；`mnt_Ticket.mnt_Version` 乐观并发，同版本两个请求更新一个 200 一个 409 `concurrency_conflict`（无静默覆盖）；`TicketNumber = Max+1` 并发冲突自动重试，耗尽返回 409 `ticket_number_conflict`；关闭校验 409 细分 `approval_pending` / `approval_rejected` / `approval_missing`；建库改用 EF Core 迁移（`Data/Migrations` 入库），不再使用 `EnsureCreated`。
- v2.3（Week17）：最小审批工作台 `/demo.html`（原生静态页，无框架：看 High + 未闭环 `#1/#5/#7`、审批通过/驳回、关闭、重开、重新发起审批，并明确显示 409 子错误码）；`GET /api/users` 范围收窄为 Employee 自己 / Engineer 本部门 / Admin 全部；一键演示脚本 `scripts/run-local-demo.ps1`。截图（Week19 登录后重截）：[admin 列表](docs/images/demo-workbench-admin.png)、[409 approval_pending](docs/images/demo-workbench-409-approval-pending.png)、[审批后关闭成功](docs/images/demo-workbench-closed.png)。
- 端点：`GET /health`（匿名）、`GET /`（跳转 `/demo.html`）、`GET /demo.html`（匿名）、`GET /openapi/v1.json` 与 `GET /scalar/v1`（匿名）、`POST /api/auth/login`（匿名）、其余 `/api/*`（Bearer）：`GET /api/users`、`GET /api/tickets`、`GET /api/tickets/{id}`、`GET /api/tickets/{id}/history|approvals`、`POST /api/tickets`、`PUT /api/tickets/{id}`、`POST /api/tickets/{id}/assign|status|approvals|approvals/resubmit`、`GET /api/exports/tickets.csv`（仅 Admin）。
- Week21（PAD 实时接入）：`run-local-demo.ps1` 新增 STEP 5 导出 `exports\opsdesk-tickets.csv`；`TicketDailyReport` 与 `HighPriorityOpenTickets_Live` 读实时导出（6/2/2/2/3/5 + 6 行；3 行 1,5,7 + 归档）；`verify-pad-live.ps1` 自动验收 PASS；旧 Excel 流保留为 v1。详见 [docs/opsdesk-pad-e2e.md](docs/opsdesk-pad-e2e.md)。
- Week22（运维加固）：`Seed__DemoUsers` 与 `OpenApi__Enabled` 显式开关（Production 默认关闭，Development 默认开启；本地 compose / 一键脚本显式开启并注明仅演示）；`POST /api/auth/login` 按 IP 5 次/分钟限流（超限 429 ProblemDetails `rate_limited`）；事务边界审计结论为所有写操作单次 `SaveChanges`（隐式事务），补失败原子性测试，不拆显式事务；`Dockerfile.opsdesk` + `docker-compose.opsdesk.yml`（非 root、healthcheck、数据卷 `opsdesk-data`、`JWT_SIGNING_KEY` 必填）；`docs/opsdesk-ops.md`。详见 [docs/opsdesk-ops.md](docs/opsdesk-ops.md)。
- Week23（新版 Web 前端）：新增 `apps/opsdesk-web`（React 19 + TypeScript + Vite 8.4.2 + Fluent UI 9，`base=/app/`，dev 代理 5174→18090，构建输出 `src/OpsDesk.Api/wwwroot/app` 已 gitignore）；hash 路由（`#/login`、`#/dashboard`、`#/tickets`、`#/tickets/:id`、`#/approvals`、`#/reports`）；登录/401 过期/退出；App Shell 响应式 + 390px；Dashboard KPI 与分布图/近期工单/待审批；工单筛选排序分页/移动卡片；详情审批/关闭/重开/重新发起 + 409 中文错误 + 确认弹窗 + 禁用原因；审批队列操作后自动刷新；导出 CSV/High+未闭环/PAD 步骤；`Program.cs` 精确路径 `/app` → `/app/`（`ApiTests` 新增 1 测试，OpsDesk **104/104**、全解决方案 **220/220**）；`Dockerfile.opsdesk` 加 `node:24-alpine` 前端构建阶段，CI 新增 `opsdesk-web` job 并在 `opsdesk-docker` 冒烟 `/app/`；`scripts/run-web-e2e.ps1` + Playwright 30 checks + 10 张截图；`docs/opsdesk-web.md`。详见 [docs/opsdesk-web.md](docs/opsdesk-web.md)。
- Week24（作品包装）：修复干净克隆体验——`run-local-demo.ps1` 升级为 6 步（STEP 1/6 自动 `npm ci` + `npm run build`，STEP 4/6 同时校验 `/demo.html` 与 `/app/` 均 200；`-SkipWebBuild` 可跳过前端构建走 `/demo.html` 保底）；新增 [docs/architecture.md](docs/architecture.md)（上下文/容器/组件、ER、登录/审批关闭重开/导出 PAD 时序、状态机、安全、一致性、部署、可观测性、测试策略、边界）；新增 [ADR-0002](docs/adr/0002-auth-jwt-demo-seed.md)（JWT/PBKDF2/种子开关）、[ADR-0003](docs/adr/0003-pad-export-contract.md)（PAD 导出契约）、[ADR-0004](docs/adr/0004-local-first-docker-security.md)（本地优先/Docker/安全默认）；新增 [docs/opsdesk-demo-script.md](docs/opsdesk-demo-script.md) 与真实演示视频 [docs/demo/opsdesk-demo.mp4](docs/demo/opsdesk-demo.mp4)（约 4 分 36 秒，中文旁白+字幕，封面 `docs/images/opsdesk-demo-cover.png`）；新增 [docs/interview-guide.md](docs/interview-guide.md)（30 秒/2 分钟/5 分钟讲法、20 问、边界声明、Tenant Sprint、简历 bullet 与作品集摘要）；文档测试数字保持 104/220。
- Week24 补充（丰富演示档与多角色登录）：`PrototypeSeeder` 增至 **8 个多角色/多部门演示账号**（2 Admin / 3 Engineer / 3 Employee）；新增 `Seed:DemoProfile=rich`（`run-local-demo.ps1 -RichDemo` / `start-opsdesk.ps1 -RichDemo`）在 8 条基线上追加 `#9–#24` 共 24 条工单（状态 Open 10 / InProgress 6 / Closed 8；优先级 High 12 / Medium 7 / Low 5；部门 Facility 9 / Production 10 / Logistics 5；审批 Pending 6 / Approved 4 / Rejected 1）；`/app/` 登录页 8 账号一键填入；新增 `scripts/verify-rich-demo.ps1`（`MULTI_ROLE: PASS`）与 `RichDemoSeedTests`；登录限流改为 `Auth:LoginRateLimit:PermitLimit` 可配置（默认仍 **5 次/分钟**，本地演示脚本显式设 100 以支持快速切换账号）；测试 **108/224**；PAD 校验与样例保持 base 8 条基线；视频/截图已在下方 v1.1 收尾中更新为 rich 档且当前截图以 rich 档为准。
- v1.1 收尾（2026-12-24）：新增 rich 多角色演示视频（4 分 29 秒、1280×720、9.2 MB、真实录制画面 + 字幕/旁白，覆盖 8 账号登录、admin2/engineer2/employee2 角色切换、#14 的 409→审批→关闭→重开、24 行导出与 base PAD 说明）；15 张 rich 截图、新封面 `docs/images/opsdesk-demo-cover.png`；`start-opsdesk-demo.cmd` 改为默认 `-Fresh -RichDemo`；新增 `samples/opsdesk/opsdesk-tickets-rich-24.csv` 与样例说明；`docs/opsdesk-demo-script.md` 重写为 v1.1 分镜与旁白稿；前端修复 rich 档导出提示（不再写死“8 条种子”）、登录页提示 `start-opsdesk-demo.cmd`；`docs/interview-guide.md` 同步 108/224 与 rich 口径。PAD 样例/输出与 `verify-pad-live.ps1` 保持 base 8 条不变。
- 规则与测试映射、5 步演示脚本、curl 示例、与云端 Dataverse 差异见 [docs/dataverse-prototype.md](docs/dataverse-prototype.md)；架构见 [docs/architecture.md](docs/architecture.md)；决策见 [docs/adr/0001-core-backend.md](docs/adr/0001-core-backend.md)、[0002](docs/adr/0002-auth-jwt-demo-seed.md)、[0003](docs/adr/0003-pad-export-contract.md)、[0004](docs/adr/0004-local-first-docker-security.md)；业务分析见 [docs/business-analysis.md](docs/business-analysis.md)；PAD 实时闭环见 [docs/opsdesk-pad-e2e.md](docs/opsdesk-pad-e2e.md)；运维安全见 [docs/opsdesk-ops.md](docs/opsdesk-ops.md)；新版前端见 [docs/opsdesk-web.md](docs/opsdesk-web.md)；演示脚本见 [docs/opsdesk-demo-script.md](docs/opsdesk-demo-script.md)；面试指南见 [docs/interview-guide.md](docs/interview-guide.md)。

## 部署

Azure Container Apps + ACR 的完整步骤见 [docs/deploy-azure.md](docs/deploy-azure.md)：云端构建镜像、Production 环境变量与密钥、Bootstrap 管理员、健康探针，以及持久化时切换到 Azure SQL。

## 演示视频

[OpsDesk 演示视频（v1.1 rich 多角色版）](docs/demo/opsdesk-demo.mp4)（1280×720，**约 4 分 29 秒**，真实应用录制画面 + 中文字幕/中文旁白）：业务问题与闭环 → v1.1 丰富演示档（8 账号 / 3 部门 / 24 工单）→ 8 账号登录 → admin2 仪表盘（8/6/24/8）→ 工单列表筛选 → #14 关闭被 409 拦截 → 审批/关闭/重开（High 自动新建 Pending）→ engineer2/employee2 角色切换（7 条只读 / 5 条无审批队列）→ 导出 24 行与报表 → PAD 实时闭环（base 8 条基线）→ 工程化与诚实边界。

- 分镜表、完整旁白稿与真实性说明：[docs/opsdesk-demo-script.md](docs/opsdesk-demo-script.md)
- 封面：[docs/images/opsdesk-demo-cover.png](docs/images/opsdesk-demo-cover.png)
- 说明：视频使用 v1.1 rich 档真实数据；PAD 段落为真实运行截图 + 校验结果，并明确说明 PAD 对账固定使用 base 8 条基线（rich 24 条不混入）；不伪造云端/Teams 画面，Docker 以 CI 结果为准（本机无 Docker CLI）。
