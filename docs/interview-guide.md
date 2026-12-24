# OpsDesk 面试与作品集指南（Week24 作品化 + 多角色丰富演示档）

- 日期：2026-12-17（2026-12-24 补充：8 个多角色/多部门演示账号与 `-RichDemo` 丰富演示档）
- 用途：面试讲述、作品集项目摘要、简历项目 bullet、现场演示预案
- 关联：[README](../README.md)、[business-analysis.md](business-analysis.md)、[architecture.md](architecture.md)、[ADR-0001–0004](adr/0001-core-backend.md)、[opsdesk-demo-script.md](opsdesk-demo-script.md)、[docs/demo/opsdesk-demo.mp4](demo/opsdesk-demo.mp4)

## 1. 三种时长讲法

### 1.1 30 秒版本（自我介绍/简历筛选）

> 我独立做了一个设备维保工单闭环平台 **OpsDesk**：.NET 10 + EF Core SQLite 后端，React 19 + Fluent UI 9 新版 Web 前端，覆盖报修、派单、High 高风险审批与关闭联动、重开重新审批、CSV 导出和 Power Automate Desktop 实时日报/清单/归档；内置 8 个多角色/多部门演示账号（2 Admin / 3 Engineer / 3 Employee），可一键切换丰富演示档（24 条跨部门工单）。核心和全解决方案共 108 / 224 个离线测试，Playwright E2E 30 项检查，CI 5 个 job（含前端构建与 Docker smoke）。项目是本地优先的：没有 M365 租户，所以我只把 Dataverse/Teams/Graph 作为 v0 附录和预研，不伪造云上结果。

### 1.2 2 分钟版本（业务 → 架构 → 取舍 → 结果）

> **业务问题**：设备科每天 30–50 张维修工单，过去靠电话/邮件/Excel，容易漏单；高温、渗漏、配电这类高风险维修缺少审批，关闭和审批没有完整审计，日报靠手工汇总。
>
> **我做的系统**：OpsDesk 把报修 → 分配 → 处理 → High 审批 → 关闭 → 重开/复审 → 导出 → PAD 日报/清单/归档串成一个闭环。后端是 .NET 10 Minimal API + EF Core SQLite + JWT/PBKDF2；前端是新版 React 19 + TypeScript + Vite 8 + Fluent UI 9（`/app/`，hash 路由），保留原生 `/demo.html` 作为保底；还有 Docker 多阶段镜像和 5 个 CI job。
>
> **关键取舍**：High 且未闭环强制审批，最新审批不是 Approved 时关闭返回 409 子错误码（`approval_pending`/`approval_rejected`/`approval_missing`）；重开 High 自动新建 Pending，旧审批留作审计；High 降级取消 Pending；用 `Version` 乐观并发和 `TicketNumber` 重试避免静默覆盖/重号；写操作都是单次 `SaveChanges` 隐式事务，所以我没有为“显式事务”增加复杂度，而是补了失败原子性测试。
>
> **自动化与工程化**：为了让 PAD 消费实时数据，我没有让桌面流直连数据库，而是提供仅 Admin 可用的固定 10 列 UTF-8 BOM CSV 导出；PAD 两条流读同一份导出，`verify-pad-live.ps1` 自动校验 `PAD_LIVE: PASS`。Production 默认关闭演示种子和 OpenAPI/Scalar，登录按 IP 限流默认 5 次/分钟（`Auth:LoginRateLimit:PermitLimit` 可配置；本地演示脚本设 100 以支持 8 个演示账号快速切换）。
>
> **结果和边界**：OpsDesk 108/108、全方案 224/224 测试，E2E 30 checks，CI 5 job 全绿，`run-local-demo.ps1` 一条命令自动构建前端/API、对账、导出（`-RichDemo` 切 24 条多角色数据）。当前没有 M365/Entra 租户，所以 Dataverse/Teams/Graph 只做本地预研附录；SQLite 单机、JWT 无刷新/吊销、限流单实例、PAD 桌面手动、Docker 本机以 CI 为准，这些边界都写在文档里。

### 1.3 5 分钟版本（配合视频/演示）

1. **0:00–0:30 业务与闭环**：讲 AS-IS 四个痛点与 TO-BE 流程，强调规则（High 审批↔关闭、重开重新审批、降级取消）。
2. **0:30–1:15 跑起来**：展示 `scripts/run-local-demo.ps1` 六步输出（自动构建前端/API、全新 SQLite 迁移/种子、`/demo.html` 与 `/app/` 200、对账 PASS、导出 8 行/10 列/BOM）与 `http://127.0.0.1:18090/app/`；如面试官想看多角色，可加 `-RichDemo` 展示 24 条跨部门工单与 8 个演示账号（`MULTI_ROLE: PASS`）。
3. **1:15–2:40 规则演示**：admin2 登录 → Dashboard（rich：High 未闭环 8 / 待审批 6 / 可见 24 / 已关闭 8）→ 打开 #14 → 关闭被 409 `approval_pending` → 带意见审批通过 → 关闭 → 重开 High 自动新建 Pending。说明 409 子错误码、版本并发与按钮禁用原因；切换 `engineer2`（本部门未闭环 7 条）/ `employee2`（仅自己 5 条）展示范围收敛；base 档旧数字（3/3/8/3、#1）可作为对照说明。
4. **2:40–3:40 自动化与数据**：导出与报表页导出 CSV（rich 24 行）；PAD `TicketDailyReport`（6/2/2/2/3/5 + 6 行）与 `HighPriorityOpenTickets_Live`（10 列/3 行 1,5,7 + 归档）仍基于 base 8 条；`verify-pad-live.ps1` → `PAD_LIVE: PASS`。说明 PAD 是桌面手动，不假装自动；PAD 样例/输出与 E2E 仍基于 base 档 8 条，演示视频/前端截图已更新为 rich 档。
5. **3:40–5:00 工程化、边界与取舍**：架构与 ADR（为什么 OpsDesk 为核心、为什么 JWT+种子开关、为什么 CSV 导出、为什么本地优先/Docker/安全默认）；测试 108/224、E2E 30、CI 5 job；诚实边界与 Tenant Sprint。结尾可播 [演示视频](demo/opsdesk-demo.mp4)（v1.1 rich 版，4 分 29 秒）。

## 2. 高频追问（20 题，诚实回答）

### 架构与选型

**Q1. 为什么仓库里有两个后端？为什么最终选 OpsDesk 为核心？**
`Maintenance.Api` 是 v0，强在通用 JWT/OpenAPI/Docker，但工单领域很薄（只有 Title/Device/Status）；OpsDesk 前身 `DataversePrototype` 有完整四表、部门范围、字段权限、审批生命周期、并发与 73 个行为测试。最终项目方向是业务闭环，所以选 OpsDesk 为唯一 System of Record，把 v0 的认证思路复用过来，`Maintenance.Api`/Teams/Graph 保留为附录（见 ADR-0001）。

**Q2. 为什么新版前端用 React + Fluent UI，而不是 Ant Design/MUI 或继续扩展 `/demo.html`？**
仓库已有 Teams Tab 的 React 19 + TS + Vite 8 + Fluent UI 9 技术栈，复用它能保持一套设计语言，也契合 M365/Power Platform 叙事；`/demo.html` 是无构建依赖的保底页，继续保留。新版前端放在 `apps/opsdesk-web`，构建到 `wwwroot/app` 由 API 同源托管 `/app/`，用 hash 路由避免改后端 SPA 路由；图表用纯 CSS/SVG，不为初期需求引入 Recharts。

**Q3. 为什么用 hash 路由而不是 History API 路由？**
前端全部静态托管在 `wwwroot/app`，hash 路由（`#/tickets`、`#/tickets/:id` 等）刷新/直达都不需要后端 fallback 重写规则，降低交付与容器配置复杂度；唯一要处理的是 `/app` 到 `/app/` 的斜杠重定向，我用精确路径中间件避免 `MapGet("/app")` 同时匹配 `/app/` 造成循环，并加了 `ApiTests` 覆盖。

**Q4. 为什么不把前端产物提交进仓库，干净克隆后 `/app/` 会不会 404？**
产物是生成物，入库容易和源码漂移，所以 `.gitignore` 忽略 `wwwroot/app/`，由构建链路生成。为了避免干净克隆体验问题，`run-local-demo.ps1` 已改为 STEP 1/6 自动 `npm ci`（缺依赖时）+ `npm run build`，并在 STEP 4/6 校验 `/app/` 返回 200 且含 `<div id="root">`；没有 Node 时可用 `-SkipWebBuild` 走 `/demo.html` 并给出明确提示。Docker 镜像内也是 Node 阶段重建，不依赖本机产物。

### 业务规则与数据一致性

**Q5. 为什么 High 且未闭环的工单必须审批？如何防止绕过？**
这是业务规则（高风险维修先审批后关闭），不是前端提示。服务层 `TicketService` 在关闭时检查 `ApprovalRequired` 与最新审批（按 CreatedAt）：Pending → 409 `approval_pending`，Rejected → 409 `approval_rejected`，缺失 → 409 `approval_missing`；前端按钮禁用只是体验层，直接调 API 也会被拦。`TicketServiceTests`、`ReliabilityTests` 和 E2E 都覆盖。

**Q6. 为什么重开 High 要重新审批？旧审批怎么处理？**
重开代表风险状态重新打开，不能沿用上一次批准。Admin 重开 High 时清 `ClosedAt`、置 `ApprovalRequired=true`、新建一条 Pending 审批并写历史；旧审批保留在 `mnt_Approval` 作为审计，关闭校验只看最新审批，所以不审批无法再次关闭。Medium/Low 重开不需要审批。

**Q7. High 降级为 Medium/Low 时为什么取消 Pending？会不会丢审计？**
降级后不再属于高风险闭环，继续挂着 Pending 会阻塞普通关闭，所以把 Pending 置为 `Cancelled`、清 `ApprovalRequired` 并写历史；审批记录本身不删除，仍可追溯。Engineer 无权降级（403），仅 Admin 可做。

**Q8. 乐观并发和 `TicketNumber` 冲突怎么处理？**
`mnt_Ticket.mnt_Version` 作为 EF 并发令牌，每次写 +1，请求带旧版本会得到 409 `concurrency_conflict`，不静默覆盖；`TicketNumber = Max+1` 撞唯一索引或 SQLite 写锁时清理 ChangeTracker 后重试，耗尽返回 409 `ticket_number_conflict`。测试里模拟了同版本双请求和 4 并发创建。

**Q9. 事务边界怎么保证？为什么没包显式事务？**
我审计了 `TicketService` 的 Create/Update/Assign/ChangeStatus/DecideApproval/ResubmitApproval：每个写操作都是单次 `SaveChangesAsync`，EF Core 自动使用隐式事务，本身就是原子的；`CreateAsync` 重试循环每次也只保存一次，失败清跟踪后重试。为了验证没有“部分落库”，补了失败原子性测试（关闭 Pending High 被 409 拒绝后 Version/Status/ClosedAt/History/Approval 都不变）。若未来出现跨多次 SaveChanges 的流程，再显式包 `BeginTransaction` 并补回滚测试。

**Q10. 角色范围是怎么实现的？为什么前端还按角色隐藏导航？**
实现分两层：JWT claims 提供身份与角色，端点/服务层按角色统一过滤（Employee 只看自己创建的；Engineer 只看本部门且 Open/InProgress；Admin 全部），列表/详情/历史/审批/写操作一致；前端隐藏审批队列、禁用按钮并显示 `action-hint` 原因只是减少误操作，安全边界仍在服务层，E2E 也验证了 employee 直接访问 `#/approvals` 会被提示且 API 本来就不允许。

### 安全与运维

**Q11. 为什么 Production 默认不写演示种子和 OpenAPI？本地怎么演示？**
`admin/Admin#123` 等 8 个演示账号写进生产是事故，接口文档也不应默认暴露。`Seed:DemoUsers` 与 `OpenApi:Enabled` 未配置时取 `Environment.IsDevelopment()`：Development 默认开，Production 默认关，只有显式 `true` 才开。本地 `run-local-demo.ps1`、`start-opsdesk.ps1` 与 `docker-compose.opsdesk.yml` 显式设置并注明“仅本地演示”，脚本退出恢复环境变量，启动日志打印开关状态（含 `Seed:DemoProfile` 与限流阈值）但不输出密钥/口令。

**Q12. 登录限流怎么做的？有什么边界？**
ASP.NET Core 内置 Rate Limiter，对 `POST /api/auth/login` 按连接 IP 固定窗口默认 5 次/分钟（`Auth:LoginRateLimit:PermitLimit` 可配置，`<=0` 回退 5），`QueueLimit=0`，超限 429 ProblemDetails `code=rate_limited` + `Retry-After`。不做永久锁定，避免被恶意锁账号。本地演示脚本显式设 100，方便 8 个演示账号快速切换（有专门测试验证 `PermitLimit=8` 时 8 账号均 200、第 9 次 429）；生产保持默认 5。边界是内存单实例计数，没配置可信代理头，反向代理后可能同 IP；多实例/公网部署要换分布式限流并配置 `UseForwardedHeaders`。

**Q13. JWT 和口令是怎么保护的？还缺什么？**
口令用 PBKDF2-HMACSHA256（随机 16 字节盐、10 万次迭代、32 字节密钥、固定时间比较）；JWT 为 HS256，校验 issuer/audience/签名/有效期（默认 60 分钟、30 秒时钟偏移），签名密钥 ≥32 字符，只从 User Secrets 或 `Jwt__SigningKey` 环境变量读取，不入库。缺口是刷新令牌/服务端吊销、HttpOnly Cookie/CSRF（当前前端与旧页都用 `sessionStorage`），以及无生产管理员 Bootstrap 流程；这些都写在边界里。

**Q14. Docker 怎么做的？本机没有 Docker 怎么保证可信？**
`Dockerfile.opsdesk` 多阶段：`node:24-alpine` 执行 `npm ci` + `npm run build` 生成前端 → `sdk:10.0` 发布 API（包含 `wwwroot/app` 与 `demo.html`）→ `aspnet:10.0` 运行时，内置 `app` 用户（UID 1654）非 root，装 `curl` 做 `HEALTHCHECK /health`，数据卷 `/app/data`，`JWT_SIGNING_KEY` 必填。我本机确实没有 Docker CLI，所以没有伪造本机验证；CI `opsdesk-docker` job 会构建镜像、检查非 root、等 healthy、断言 `/demo.html` 与 `/app/`、登录导出 8 行、OpenAPI，并 restart 后确认 8 条工单仍在卷里。

**Q15. 为什么仓库里还有 Maintenance.Api/Teams/Graph？会不会显得杂？**
它们是真实的学习演进轨迹（v0 和 M365 预研），有独立测试（Maintenance 70、GraphDemo 12、TicketBot 34）并在 CI 保留，但不参与 OpsDesk 主流程；README 首屏以 OpsDesk 为主，历史放在附录。这样既保留历史证据，又避免两套真相；ADR-0001 专门解释了为什么降为附录。

### 自动化与质量

**Q16. 为什么 PAD 不直接调 API，而用 CSV？PAD 手动怎么算自动化？**
PAD 是桌面 GUI 流，处理 JWT/JSON/分页更脆也更难演示；API 导出固定 10 列 UTF-8 BOM CSV 是更窄、更可测的契约（`ExportTests` 8 个 + `PadCsvConsistencyTests` + E2E 都钉住表头/行数/BOM/过滤）。PAD 做它擅长的文件读写：日报与高优先级清单/归档，`verify-pad-live.ps1` 自动校验输出，`run-local-demo.ps1` 自动准备输入与对账。桌面 GUI 手动运行是诚实边界，不放进 CI 也不假装一键自动。

**Q17. 测试怎么分层？为什么是 108/224 和 30 个 E2E？**
`tests/OpsDesk.Tests` 108 个：服务规则与并发（TicketService 41、Reliability 9 等）、API 集成（Api 20、Auth 14、Export 8、OpsHardening 9、Migration 1、PadCsv 1、RichDemoSeed 3）；其他项目保留 Maintenance 70、GraphDemo 12、TicketBot 34，合计 224。浏览器 E2E 30 checks（base 档 8 条）覆盖登录 → Dashboard → 筛选/空态 → 409 → 审批 → 关闭 → 重开 → CSV 下载校验 → 审批队列自动刷新 → 390px → 角色只读 → 无异常。E2E 依赖本机 Edge 不进 CI，CI 覆盖构建、测试、前端构建与容器冒烟。

**Q18. 前端是怎么做得“像产品”的？**
靠一致的设计 token 和完整状态，而不是堆功能：登录/过期/退出、App Shell 当前用户与角色、Dashboard KPI 与分布/待审批/近期、工单筛选排序分页、详情审批/时间线/版本/409 中文错误、审批队列自动刷新、报表导出与 PAD 步骤；登录页提供 8 个多角色/多部门演示账号一键填入（两列布局，1280×720 与 390px 无溢出）；加上 skeleton、空态、页面/操作错态、toast、确认弹窗、按钮禁用原因、`:focus-visible`、390px 卡片与抽屉。明确不做深色模式、国际化、拖拽看板、假数据图表、通知中心、SSO/聊天/Copilot。

**Q19. 如果数据量变大/多实例/上云，架构要怎么改？**
SQLite 换 SQL Server/Azure SQL（EF Core 迁移已在），乐观并发/唯一索引保留；登录限流换分布式（Redis）并配置可信代理头；JWT 引入刷新令牌/吊销或接 Entra ID；导出改异步任务/对象存储或直接接 Dataverse/Power BI；前端按路由代码分割降低首包（当前约 605 kB）；加 OpenTelemetry 指标/追踪与集中日志；PAD 桌面流可逐步被 Power Automate 云流或定时任务替代，但保留 CSV 契约兼容。

**Q20. 这个项目你最满意和最遗憾的地方？再做两周会做什么？**
最满意的是把“规则—错误码—前端提示—测试—文档”打通：例如 `approval_pending` 同时出现在服务层、ProblemDetails、前端中文横幅和 E2E 断言里；还有 PAD 实时闭环用自动校验脚本把手工桌面流变成可核验证据。
最遗憾的是时间和无租户限制，真实 Dataverse/Entra/Teams/Graph 只能留附录；产品层还缺生产管理员 Bootstrap、刷新令牌、分布式限流、前端拆包与浏览器 E2E 进 CI。
再做两周优先：完成作品化文档/视频/面试叙事（本指南即其中一部分）；补生产 Bootstrap CLI 与可观测性；按路由拆包并把 E2E 接入带浏览器的 CI runner。

## 3. 设计取舍速查

| 决策 | 选择 | 代价 / 边界 | 详见 |
| --- | --- | --- | --- |
| 核心后端 | OpsDesk 为唯一 System of Record；Maintenance/Teams/Graph 降为 v0 附录 | v0 测试保留但不演进；两套认证代码短期重复 | [ADR-0001](adr/0001-core-backend.md) |
| 认证与种子 | JWT HS256 + PBKDF2；Production 默认不写演示种子、不开 OpenAPI | 无刷新令牌/吊销、无生产 Bootstrap、限流单实例 | [ADR-0002](adr/0002-auth-jwt-demo-seed.md) |
| PAD 导出契约 | API 导出固定 10 列 CSV，PAD 手动读文件，`verify-pad-live.ps1` 校验 | 桌面流手动、日期/文件名硬编码 | [ADR-0003](adr/0003-pad-export-contract.md) |
| 部署与安全默认 | 本地优先 + Docker 多阶段非 root/healthcheck/卷 + 安全默认值；CI 验证容器 | 本机无 Docker、SQLite 单机、作品化后置风险 | [ADR-0004](adr/0004-local-first-docker-security.md) |
| 新版前端 | React 19 + Fluent UI 9，hash 路由，同源 `/app/`，`/demo.html` 保底 | JS 单包约 605 kB 未拆包；E2E 依赖本机 Edge | [opsdesk-web.md](opsdesk-web.md) |

## 4. 边界声明（面试/文档可直接引用）

- **无租户**：没有 M365/Entra 租户；Dataverse、Teams、Graph、SharePoint 仅为 v0/预研附录，不伪造云上结果。
- **存储**：SQLite 单机文件库，不支持多副本并发写/横向扩展；容器数据卷备份/重置见 [opsdesk-ops.md](opsdesk-ops.md) §2.2。
- **认证**：JWT 无刷新令牌/服务端吊销/SSO；前端 token 在 `sessionStorage`，生产需评估 HttpOnly Cookie/CSRF/XSS。
- **限流/代理**：内存单实例、按连接 IP；未配置可信代理头。
- **生产账号**：Production 默认不种子，无正式 Bootstrap 管理员流程。
- **PAD**：桌面 GUI 流手动运行、不进 CI；日期/文件名硬编码 `2026-12-13`；数据可复现依赖全新种子库。
- **Docker**：本机无 Docker CLI，容器以 CI `opsdesk-docker` 通过为准。
- **前端**：`wwwroot/app` 为 gitignore 构建产物（`run-local-demo.ps1` 自动构建；`-SkipWebBuild` 走 `/demo.html`）；JS 单包约 605.79 kB（gzip 168.66 kB）；浏览器 E2E 不进 CI。
- **可观测性**：只有 `/health`、启动开关日志与默认控制台日志，无集中指标/追踪。
- **PL-900**：模块 1–2 笔记完成；模块 3–4 与自测按岗位需要后置。

## 5. 数字核对表（讲之前快速核对）

| 项 | 数字 |
| --- | --- |
| OpsDesk 测试 / 全解决方案 | **108 / 224**（OpsDesk 108 + Maintenance.Api 70 + GraphDemo 12 + TicketBot 34） |
| 浏览器 E2E | **30 checks**（Playwright + 本机 Edge；base 档 8 条） |
| CI jobs | **5**：Build/Test/Coverage、Teams Tab Build、OpsDesk Web Build、OpsDesk Docker Build/Smoke、Docker Build/Health Smoke |
| 演示账号 | **8 个**：2 Admin（`admin` Facility / `admin2` Production）、3 Engineer（`engineer` Facility / `engineer2` Production / `engineer3` Logistics）、3 Employee（`employee` Production / `employee2` Logistics / `employee3` Facility） |
| 种子工单 | base 档 **8 条**；High 未闭环 3（`#1/#5/#7`）；待审批 3；已关闭 3；`-RichDemo` 为 **24 条**（Open 10 / InProgress 6 / Closed 8；High 12 / Medium 7 / Low 5；Facility 9 / Production 10 / Logistics 5；审批 6 Pending / 4 Approved / 1 Rejected） |
| 可见范围（base） | Admin 8 / Engineer 2 / Employee 4；（rich：`admin`/`admin2` 24、`engineer3` 4、`employee2` 5 等按部门与本人） |
| CSV 导出 | 10 列固定表头、UTF-8 BOM；base 8 行、823 字节（rich 24 行、2347 字节）；文件名 `opsdesk-tickets-<yyyyMMdd>.csv` |
| PAD 输出 | 日报 6/2/2/2/3/5 + 6 行明细（#2/#4/#5/#6/#7/#8）；高优先级 10 列/3 行（1,5,7）+ 归档（仅 base 档） |
| 演示脚本 | `run-local-demo.ps1` 6 步（STEP 1/6 自动构建前端；`-RichDemo` 走 `verify-rich-demo.ps1` 输出 `MULTI_ROLE: PASS`）；`verify-pad-live.ps1` → `PAD_LIVE: PASS` |
| 限流 | 登录默认 5 次/分钟，`Auth:LoginRateLimit:PermitLimit` 可配置；本地演示脚本显式设 100 以支持 8 账号快速切换 |
| 证据 | 15 张 rich 前端截图 `docs/images/opsdesk-web-*.png`；演示视频约 4 分 29 秒（v1.1 rich 版）；PR #26（多角色丰富档）；tag `v1.1-opsdesk` |
| 前端产物 | JS 605.79 kB（gzip 168.66 kB）、CSS 22.24 kB（Vite 提示 >500 kB 未拆包） |

## 6. 现场演示预案

- **首选（约 1 分钟，rich 多角色版）**：
  1. 双击 `start-opsdesk-demo.cmd`，或 `powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -RichDemo -KeepRunning`（8 账号 / 24 条；全新种子库、`/app/` 200、`MULTI_ROLE: PASS`、导出 24 行）；
  2. 浏览器打开 `http://127.0.0.1:18090/app/`，点 `admin2` 登录；
  3. 搜索「冲压机」打开 #14 → 关闭 → 展示 409 `approval_pending` → 审批通过 → 关闭 → 重开 High 新建 Pending；
  4. 切 `engineer2`（7 条只读）/ `employee2`（5 条，无审批队列）；回到 admin2 的「导出与报表」展示 24 行 CSV、High+未闭环 8 条。
- **base / PAD 演示（约 1 分钟）**：`run-local-demo.ps1 -KeepRunning`（默认 base 8 条）→ admin 登录 → #1 关闭 409 → 审批/关闭/重开 → 报表导出 8 行；PAD 两条流与 `verify-pad-live.ps1` 仍用 base 档。
- **回退 1**：若 Node 不可用或前端没构建，使用 `-SkipWebBuild` 或直接打开 `http://127.0.0.1:18090/demo.html`（旧版保底，base 数据）。
- **回退 2**：无法现场启动环境时播 [演示视频](demo/opsdesk-demo.mp4)（v1.1 rich 版，4 分 29 秒）；或用官方 CI/PR 记录展示 5 个 job 绿与 `/app/` 冒烟。
- **PAD 展示**：展示 `docs/images/opsdesk-pad-daily-live.png`、`opsdesk-pad-high-live.png` 与 `verify-pad-live.ps1` 输出；明确 PAD 是桌面手动运行。
- **安全**：不在终端/浏览器里打开 DevTools 显示 token；不展示真实密钥（演示脚本每次随机生成，仓库只有演示口令）。

## 7. Tenant Sprint（如果拿到租户）

1. **身份与租户**：注册 Entra 应用、配置 redirect URI/权限；先评估用 Entra ID 登录替换本地账号（保留本地演示账号开关给离线演示）。
2. **Teams/Graph/SharePoint**：把 v0 Teams Tab/Bot/Graph 预研适配到 OpsDesk API（而非反向）；启用 Graph 通知/归档需真实订阅、密钥与租户权限，逐项跑通后补验收。
3. **Dataverse/Power Platform**：把四表模型映射到 Dataverse（表/列/选择项/关系/安全角色/审计）；PAD 桌面流可逐步迁移到云流或保留为人工兜底，保持 CSV 契约兼容。
4. **生产化**：Bootstrap 管理员 CLI/首次初始化；分布式限流 + 可信代理头；JWT 刷新/吊销或 Entra；SQL Server/Azure SQL + 备份；OpenTelemetry/日志指标；HTTP 仅反向代理 TLS。
5. **验收方式**：每项写真实云上证据（截图/运行记录）并更新边界表；不再需要标注“待租户”的项才移出边界。

## 8. 简历项目 bullet 与作品集摘要

### 8.1 简历 bullet（可直接使用，数字按当前仓库核对）

- **OpsDesk — 设备维保工单闭环平台（个人项目）**
  - 独立交付全栈工单闭环平台：.NET 10 Minimal API + EF Core SQLite + JWT/PBKDF2/RBAC 后端，React 19 + TypeScript + Vite 8 + Fluent UI 9 新版 Web 前端（`/app/`，保留 `/demo.html` 保底），覆盖报修→派单→High 审批↔关闭联动→重开→CSV 导出→PAD 实时日报/高优先级/归档；内置 8 个多角色/多部门演示账号与 `-RichDemo` 24 条跨部门演示档；**108 个 OpsDesk / 224 个全方案离线测试、30 项 Playwright E2E、CI 5 个 job（含前端构建与 Docker smoke）全绿**。
  - 设计并实现 **High 审批↔关闭联动、重开重新审批、降级取消审批、`Version` 乐观并发、编号冲突重试、409 子错误码** 与失败原子性测试；审计写操作均为单次 `SaveChangesAsync` 隐式事务，不引入多余显式事务。
  - 工程化与安全：**Docker 多阶段**（Node 构建前端→SDK 发布→非 root 运行时/healthcheck/数据卷）、Production 默认关闭演示种子与 OpenAPI/Scalar、登录按 IP 限流默认 5 次/分钟（可配置，本地脚本设 100）、随机临时密钥不落库；一键演示脚本自动构建前端与导出，PAD 实时链路自动校验 `PAD_LIVE: PASS`。
  - 本地优先与诚实边界：无 M365/Entra 租户，Dataverse/Teams/Graph 仅作 v0 附录与预研；产出架构文档、4 篇 ADR、演示视频（v1.1 rich 版，4 分 29 秒；PAD 段仍用 base 8 条）、面试指南与完整边界声明。

### 8.2 作品集/README 摘要（约 100 字）

> **OpsDesk** 是一个本地优先的设备维保工单闭环平台：报修 → 派单 → High 高风险审批 ↔ 关闭 → 重开/复审 → CSV 导出 → PAD 实时日报/高优先级/归档。.NET 10 + EF Core SQLite + JWT/RBAC 后端，React + Fluent UI 新版 Web 前端，Docker 多阶段与 5 job CI；内置 8 个多角色/多部门演示账号与 24 条丰富演示档；108/224 测试、30 项 E2E、PAD 自动校验。无租户环境不伪造云上结果，边界全部如实记录。

### 8.3 链接清单（投递/作品集用）

- 仓库：[github.com/miiikol/Test-Project-.NET-](https://github.com/miiikol/Test-Project-.NET-)（tag `v1.1-opsdesk`）
- 入口与演示：[README](../README.md)；视频：[docs/demo/opsdesk-demo.mp4](demo/opsdesk-demo.mp4)
- 文档：[architecture.md](architecture.md)、[ADR-0001](adr/0001-core-backend.md)–[ADR-0004](adr/0004-local-first-docker-security.md)、[opsdesk-web.md](opsdesk-web.md)、[opsdesk-ops.md](opsdesk-ops.md)、[opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)、[business-analysis.md](business-analysis.md)、[opsdesk-demo-script.md](opsdesk-demo-script.md)
