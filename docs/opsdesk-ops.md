# OpsDesk 运维与安全边界（Week22；Week24 补充多角色演示档与可配置限流）

- 日期：2026-12-16（2026-12-24 补充：8 个演示账号、`Seed:DemoProfile` 与 `Auth:LoginRateLimit:PermitLimit` 可配置）
- 范围：本地运行 vs Docker 容器、环境变量与默认开关、数据卷/备份/重置、登录限流、事务边界、安全边界
- 关联：[README](../README.md)、[dataverse-prototype.md](dataverse-prototype.md)、[business-analysis.md](business-analysis.md)、[opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)

## 1. 本地运行 vs Docker

| 方式 | 环境（ASPNETCORE_ENVIRONMENT） | 演示种子 `Seed__DemoUsers` | 文档 `OpenApi__Enabled` | 用途 |
| --- | --- | --- | --- | --- |
| `dotnet run --project src/OpsDesk.Api --launch-profile http` | Development | 默认 **true**（未显式配置时） | 默认 **true** | 本地开发；`/openapi/v1.json`、`/scalar/v1` 可访问 |
| `scripts/run-local-demo.ps1` | 直接运行 DLL，默认 Production | 脚本显式设 `Seed__DemoUsers=true`（`Seed__DemoProfile=base\|rich`，`-RichDemo` 为 24 条） | 脚本显式设 `OpenApi__Enabled=true` | 一键演示（全新临时 SQLite + 随机 JWT 密钥 + 导出 + 登录限流设 100）；脚本退出恢复环境变量 |
| `start-opsdesk.cmd` / `scripts/start-opsdesk.ps1` | Production（脚本显式） | 脚本显式设 `Seed__DemoUsers=true`（仅本地；`-RichDemo` 设 `Seed__DemoProfile=rich`） | 脚本显式设 `OpenApi__Enabled=true`（仅本地） | 一键启动（构建前端/API、独立 API 窗口、自动开 `/app/`）；默认持久化 DB `%LOCALAPPDATA%\OpsDesk\opsdesk.db`；`-Fresh` 重置；`-RichDemo` 丰富演示档；`-NoBrowser`/`-SkipWebBuild`/`-Port`/`-DataDir` 可选 |
| `docker-compose.opsdesk.yml` | Production（compose 显式） | compose 显式 `Seed__DemoUsers: "true"`（**仅本地演示**） | compose 显式 `OpenApi__Enabled: "true"`（**仅本地演示**） | 本地容器化演示 |
| 直接部署二进制/镜像且不设开关 | Production | 默认 **false**（不写任何演示账号） | 默认 **false**（不映射 `/openapi/v1.json`、`/scalar/v1`） | 安全默认：不会自动创建 `admin/Admin#123`，不暴露接口文档 |

> 开关值也可用 appsettings/命令行提供；环境变量使用双下划线（`Seed__DemoUsers`、`OpenApi__Enabled`）。
> 注意：Production 且未显式开启种子时，数据库迁移后**没有任何用户**；当前没有内置管理员引导流程（见 §6 边界）。

## 2. Docker 容器化

文件：
- `Dockerfile.opsdesk`：多阶段构建（`node:24-alpine` web-build → `sdk:10.0` → `aspnet:10.0`），Node 阶段在镜像内 `npm ci` + `npm run build` 构建新版前端（`apps/opsdesk-web`）并把产物复制到 `src/OpsDesk.Api/wwwroot/app/`，SDK 阶段发布 `OpsDesk.Api`（含 `wwwroot/demo.html` 保底与 `wwwroot/app/` 新版前端），内置 `app` 非 root 用户（UID 1654），安装 `curl` 供 healthcheck，监听 8080，`HEALTHCHECK` 请求 `/health`。`.dockerignore` 排除 `**/node_modules`、`**/*.tsbuildinfo` 与 `src/OpsDesk.Api/wwwroot/app`，不依赖本机构建产物。
- `docker-compose.opsdesk.yml`：服务 `opsdesk` / 容器 `opsdesk-api`，映射 `18090:8080`，命名卷 `opsdesk-data:/app/data`，SQLite 文件 `/app/data/opsdesk.db`；`Jwt__SigningKey` 必须由环境变量 `JWT_SIGNING_KEY` 提供（≥32 字符，无默认值）。
- 既有 `Dockerfile` 与 `docker-compose.yml`（Maintenance.Api v0）保持不变；两个 compose 使用不同容器名、端口、镜像与卷，互不影响。

### 2.1 启动（PowerShell）

```powershell
# 至少 32 个字符的随机密钥（不要提交到仓库；生产用密钥管理）
$env:JWT_SIGNING_KEY = -join ((1..48) | ForEach-Object { '{0:x}' -f (Get-Random -Max 16) })
docker compose -f docker-compose.opsdesk.yml up -d --build
docker compose -f docker-compose.opsdesk.yml ps   # 等待 opsdesk-api 显示 healthy
```

- 新版 Web 前端：`http://localhost:18090/app/`（`admin / Admin#123`，仅本地演示种子）；旧版工作台保底：`http://localhost:18090/demo.html`
- 健康检查：`http://localhost:18090/health`（匿名）
- OpenAPI/Scalar：`http://localhost:18090/openapi/v1.json`、`http://localhost:18090/scalar/v1`（compose 本地显式开启；生产默认关闭）
- 登录 + 导出（Bearer）：

```powershell
$token = (Invoke-RestMethod -Method Post -Uri http://localhost:18090/api/auth/login -ContentType 'application/json' `
  -Body '{"username":"admin","password":"Admin#123"}').accessToken
Invoke-WebRequest -Uri http://localhost:18090/api/exports/tickets.csv -Headers @{ Authorization = "Bearer $token" } -OutFile exports\opsdesk-tickets-container.csv
```

### 2.2 数据卷、持久化与重置

- SQLite 文件位于命名卷 `opsdesk-data` 的 `/app/data/opsdesk.db`；`docker compose restart` 或重建容器后数据仍在（卷首次挂载继承 `app` 属主，允许非 root 写）。
- 备份（任选其一）：
  - `docker cp opsdesk-api:/app/data/opsdesk.db .\backup\opsdesk-<date>.db`
  - `docker run --rm -v opsdesk-data:/data -v ${PWD}:/backup alpine tar czf /backup/opsdesk-data-<date>.tgz -C /data .`
- 重置（**清空数据**，下次启动因 compose 开启种子会重新写入 8 条演示数据）：

```powershell
docker compose -f docker-compose.opsdesk.yml down -v
docker compose -f docker-compose.opsdesk.yml up -d --build
```

- 停止但保留数据：`docker compose -f docker-compose.opsdesk.yml down`（不带 `-v`）。
- 本地非容器方式（`dotnet run` / `run-local-demo.ps1`）不写仓库：`run-local-demo` 每次用 `%TEMP%\opsdesk-demo-*.db` 临时库，退出即清理进程；手动运行默认库为 `src/OpsDesk.Api` 工作目录下 `opsdesk.db`。

## 3. 环境变量

| 变量 / 配置键 | 说明 | 默认 / 约束 |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | 运行环境 | compose 用 `Production`（仍显式开演示开关）；`launchSettings` 为 `Development` |
| `ASPNETCORE_URLS` | 监听地址 | 容器内 `http://+:8080`；compose 映射 18090 |
| `ConnectionStrings__Default` | SQLite 连接串 | 本地默认 `Data Source=opsdesk.db`；compose `Data Source=/app/data/opsdesk.db` |
| `Jwt__Issuer` / `Jwt__Audience` / `Jwt__ExpiryMinutes` | JWT 校验参数 | `OpsDesk` / `OpsDesk.Client` / `60`（1–1440） |
| `Jwt__SigningKey` | JWT HS256 签名密钥 | **必须显式提供且 ≥32 字符**；仅 User Secrets（本地 `dotnet run`）或环境变量；仓库不提交真实密钥 |
| `JWT_SIGNING_KEY` | compose 变量替换 | 未设置时 compose 直接报错；传入 `Jwt__SigningKey` |
| `Seed__DemoUsers` | 是否写入 8 个多角色/多部门演示账号（`admin`/`admin2`/`engineer`/`engineer2`/`engineer3`/`employee`/`employee2`/`employee3`）与基础 8 条种子工单 | Development 默认 true；**Production 默认 false**；仅 `true`（不区分大小写）时写入；本地 compose/脚本显式开启 |
| `Seed__DemoProfile` | 种子档位：`base`（默认，8 条工单）或 `rich`（追加 `#9–#24`，合计 24 条跨部门工单） | 默认 `base`；仅当 `Seed__DemoUsers=true` 时生效；`rich` 幂等追加 |
| `Auth__LoginRateLimit__PermitLimit` | 登录限流固定窗口内允许次数（每分钟、按 IP） | 默认 `5`；`<=0` 回退 5；本地演示脚本显式设 `100` 以支持 8 账号快速切换，**生产保持默认** |
| `OpenApi__Enabled` | 是否映射 `/openapi/v1.json` 与 `/scalar/v1` | Development 默认 true；**Production 默认 false**；显式 true/false 优先 |

## 4. 安全加固（Week22）

### 4.1 演示种子开关

- 实现：`Program.cs` 读取 `Seed:DemoUsers`（环境变量 `Seed__DemoUsers`），未配置时取 `builder.Environment.IsDevelopment()`；`Database.Migrate()` 始终执行，仅当开关为 true 时调用 `PrototypeSeeder.Seed(db)`（幂等）；随后若 `Seed:DemoProfile=rich` 再调用 `PrototypeSeeder.SeedRichDemo(db)`（幂等追加 `#9–#24`）。
- 效果：Production 默认不创建演示账号，直接部署不会出现 `admin / Admin#123`；本地 compose 与 `run-local-demo.ps1` 显式开启并在文件/输出中注明“仅本地演示”。
- 测试：`OpsHardeningTests` 覆盖 Production 默认不种子（登录 401）、Production 显式 true 种子（admin 可见 8 条）、Development 默认种子；`RichDemoSeedTests` 覆盖 8 账号、24 条分布、角色范围与 rich API 冒烟。

### 4.2 OpenAPI / Scalar 开关

- 实现：`OpenApi:Enabled`（环境变量 `OpenApi__Enabled`），未配置时取 `IsDevelopment()`；仅启用时调用 `app.MapOpenApi()` 与 `app.MapScalarApiReference()`；`/api/*` 仍要求 Bearer，`/health` 匿名。
- 效果：Production 默认 `/openapi/v1.json` 与 `/scalar/v1` 返回 404；需要本地/演示时显式设 `OpenApi__Enabled=true`（compose 已注明仅本地演示）。
- 测试：Production 默认 404、Production 显式 true 200（含 `Bearer` securityScheme）、Development 显式 false 404；开发默认 200 由既有 `ExportTests` 覆盖。

### 4.3 登录限流

- 实现：ASP.NET Core 内置 Rate Limiter；`POST /api/auth/login` 使用 `login` 策略，按 `HttpContext.Connection.RemoteIpAddress`（缺失时 `unknown`）分区，固定窗口默认 **5 次/分钟**（`Auth:LoginRateLimit:PermitLimit` 可配置，`<=0` 回退 5），`QueueLimit=0`。超限返回 **429 ProblemDetails**，`extensions.code = "rate_limited"`，若限流租约提供重试信息则带 `Retry-After` 头。仅作用于登录端点，其他 API 不受影响。
- 效果：默认配置下正常登录在前 5 次内不受影响；第 6 次（含正确密码）返回 429；窗口到期后自动恢复。本地演示脚本（`run-local-demo.ps1`/`start-opsdesk.ps1`）显式设 `Auth__LoginRateLimit__PermitLimit=100`，避免 8 个演示账号快速切换时被限流；生产保持默认 5。
- 测试：`Login_RateLimit_AllowsFiveRequestsPerMinute_ThenReturns429Problem` 验证 4 次错误密码 401 + 第 5 次正确密码 200 + 第 6/7 次 429 `rate_limited`；`Login_RateLimit_PermitLimitIsConfigurable_AndAllEightDemoAccountsCanLogin` 验证 `PermitLimit=8` 时 8 个演示账号全部 200、第 9 次 429。
- 边界：内存计数、按实例独立；未配置可信反向代理头（`UseForwardedHeaders`），代理后所有请求可能视为同一 IP。多实例/公网部署需换成分布式限流并评估可信代理。

### 4.4 事务边界审计（P1）

审计结果：`TicketService` 所有写操作（`CreateAsync`/`UpdateAsync`/`AssignAsync`/`ChangeStatusAsync`/`DecideApprovalAsync`/`ResubmitApprovalAsync`）均为**单次 `SaveChangesAsync`**；`CreateAsync` 的并发重试循环每次尝试也只调用一次 `SaveChangesAsync`，失败时 `ChangeTracker.Clear()` 丢弃本次新增实体后重试。EF Core 对单次 `SaveChanges` 使用隐式事务，因此这些写操作本身是原子的。

- 结论：**不拆成多次保存、不额外包显式事务**（避免为“显式事务”引入不必要的复杂度与嵌套事务问题）；若未来出现跨多次 `SaveChanges` 的流程，再显式包 `BeginTransaction` 并补回滚测试。
- 测试：`FailedWrite_ClosePendingHigh_IsAtomic_NoPartialHistoryOrVersionChange` 验证关闭 Pending High 工单返回 409 后，工单 `Version`、`Status`、`ClosedAt`、历史数量、审批数量与审批状态均未变化（无部分写入）。
- 历史波及其他约束：乐观并发版本（`mnt_Version`）与唯一索引/编号重试保持不变。

## 5. 验证记录（2026-12-16）

- Week24 补充（多角色丰富演示档）：`PrototypeSeeder` 扩为 8 个演示账号（2 Admin / 3 Engineer / 3 Employee，覆盖 Facility / Production / Logistics）；新增 `Seed:DemoProfile=rich`（`-RichDemo`）在 base `#1–#8` 上追加 `#9–#24` 共 24 条；登录限流改为可配置（默认仍 5，本地演示脚本设 100）；`tests/OpsDesk.Tests` **108/108**、全解决方案 **224/224**；`run-local-demo.ps1 -RichDemo` PASS（`MULTI_ROLE: PASS`、导出 24 行）；base 模式与 `verify-pad-live.ps1` 保持 PASS；`start-opsdesk.ps1`/`start-opsdesk.cmd` 一键启动入口入库（默认持久化 DB，仅本地演示）。PAD 输入/输出/样例仍对应 base 8 条；v1.1 收尾已更新演示视频与 15 张前端截图为 rich 档，`start-opsdesk-demo.cmd` 默认 `-Fresh -RichDemo`，并新增 rich 导出样例 `samples/opsdesk/opsdesk-tickets-rich-24.csv`。详见 [README](../README.md)、[architecture.md](architecture.md)。
- Week24 更新：`scripts/run-local-demo.ps1` 升级为 6 步（STEP 1/6 自动构建前端、STEP 4/6 校验 `/demo.html` 与 `/app/` 200，支持 `-SkipWebBuild`），删除本机 `wwwroot/app` 产物后回归 PASS（`APP: .../app/ -> HTTP 200 (root div)`、`RECONCILE: PASS`、`EXPORT: PASS`）；`tests/OpsDesk.Tests` **104/104**、全解决方案 **220/220** 保持；`verify-pad-live.ps1` → `PAD_LIVE: PASS`；新增架构文档、ADR 0002–0004、演示脚本/视频、面试指南，但容器流程与安全默认值未变。详见 [architecture.md](architecture.md)、[opsdesk-demo-script.md](opsdesk-demo-script.md)。
- Week23 基线：`tests/OpsDesk.Tests` **104/104**（新增 `ApiTests.AppRoute_RedirectsToTrailingSlashForStaticShell`）、全解决方案 **220/220**；`apps/opsdesk-web` `npm run build` 通过；`scripts/run-web-e2e.ps1` 输出 `WEB_E2E: PASS (30 checks)`、`WEB_E2E_SCRIPT: PASS`（含 409、审批、关闭、重开、CSV 导出、审批队列、390px、角色只读）；`/app` → 302 `/app/`、`/app/` 200、`/demo.html` 200。CI 新增 `opsdesk-web` job（`npm ci` + `npm run build` + artifact），`opsdesk-docker` 增加的 `/app/` 冒烟 `curl -fsS http://localhost:18090/app/ | grep -q '<div id="root">'` 由 CI 验证（本机无 Docker）。详见 [opsdesk-web.md](opsdesk-web.md)。
- Week22 基线：`tests/OpsDesk.Tests` **103/103**（新增 `OpsHardeningTests` 8 个：种子/OpenAPI 开关 6 + 限流 1 + 原子性 1）；全解决方案 **219/219**（Maintenance.Api 70 + GraphDemo 12 + TicketBot 34 + OpsDesk 103）。
- 本地脚本：`scripts/run-local-demo.ps1` 默认模式（显式注入 `Seed__DemoUsers=true`/`OpenApi__Enabled=true`）退出码 0：`RECONCILE: PASS`、`EXPORT: ... (rows=8, cols=10, bytes=823, bom=true)`、`EXPORT: PASS`、`CLEANUP` 正常；`scripts/verify-pad-live.ps1` 输出 `PAD_LIVE: PASS`。
- Production 默认开关冒烟（Release DLL、未设置 `Seed__DemoUsers`/`OpenApi__Enabled`）：

```text
PROD_HEALTH=Healthy
PROD_LOGIN_HTTP=401
PROD_OPENAPI_HTTP=404
PROD_SCALAR_HTTP=404
```

- Docker：本机未安装 Docker Desktop/CLI，无法在本机执行镜像构建；已新增 CI job **`OpsDesk Docker Build / Smoke`**（`docker compose -f docker-compose.opsdesk.yml config/build`、非 root UID 检查、启动等待 healthy、`/health` 与 `/demo.html`、admin 登录 + CSV 导出 8 行 + `/openapi/v1.json` + `/scalar/v1`、`docker compose restart` 后仍 healthy 且工单仍为 8 条验证卷持久化、失败打印日志、结束 `down -v`）。以该 job 通过作为容器验收证据。

## 6. 已知安全/运维边界

- **无内置生产管理员引导**：Production 关闭种子后数据库无用户；当前需通过受控方式（显式临时开关或运维 SQL/后续 CLI）创建账号，尚未提供正式 Bootstrap 流程。
- **限流为单实例内存**：见 §4.3；不保护网关/代理层。
- **JWT**：无刷新令牌/服务端吊销；密钥轮换需重启并重新登录；本地/容器为 HTTP，生产需在反向代理终止 TLS。
- **SQLite**：单机文件库；不支持多副本并发写/横向扩展；备份见 §2.2。
- **OpenAPI/Scalar**：即使开启也仅本地/演示用途；Scalar UI 无 OAuth 登录流（手动填 Bearer）。
- **演示账号口径**：`Seed__DemoUsers=true` 会把 8 个多角色/多部门演示账号（`admin`/`admin2`/`engineer`/`engineer2`/`engineer3`/`employee`/`employee2`/`employee3`）及默认开发口令写入数据库（幂等），**禁止在公网/生产环境开启**；`Seed__DemoProfile=rich` 仅追加演示工单，不改变规则；密码哈希为 PBKDF2-HMACSHA256，但口令本身是公开演示口令。
- **PAD**：桌面 GUI 流仍手动运行，不进入 CI；容器演示不改变 PAD 读取本地 `exports\opsdesk-tickets.csv` 的流程。
- **Docker 本机未实跑**：本机无 docker 命令；容器构建/健康/持久化以 CI `opsdesk-docker` job 为准（若 CI 环境不满足，需在具备 Docker 的机器复跑 §2 命令）。
- **新版前端构建产物不入库**：`src/OpsDesk.Api/wwwroot/app/` 被 `.gitignore` 忽略；`scripts/run-local-demo.ps1` 的 STEP 1/6 会自动 `npm ci` + `npm run build` 并在 STEP 4/6 校验 `/app/` 200，干净克隆直接用一条命令即可看到新版前端（`-SkipWebBuild` 可跳过构建走 `/demo.html` 保底）；仅手动 `dotnet run` 前需在 `apps/opsdesk-web` 执行 `npm run build`。容器内由 Node 阶段自动重建，无需本机构建。
