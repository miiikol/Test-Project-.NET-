# M365 / Teams 开发环境与租户路线

> 目标：为 Maintenance.Api 的 M365 扩展（Teams 应用 / Microsoft Graph 集成）准备可执行的开发环境。
> 当前前提：**只有个人 Microsoft 账号**，没有 M365 租户，也没有方便使用的信用卡。

## 1. 资格核对与路线结论

| 方案 | 结论 | 依据 |
| --- | --- | --- |
| Microsoft 365 开发者计划（E5 sandbox） | ❌ 当前不可用 | 2026 版要求资格路径（Visual Studio Professional/Enterprise、ISV Success/合作伙伴、Premier/Unified Support）并绑定有效账单账户；官方说明账单验证无法绕过 |
| 用个人 Microsoft 账号做 Teams 开发 | ❌ 不支持 | 官方 Teams 开发前提明确写明：Microsoft 365 personal account can't be used |
| 学校 / 公司 M365 租户 | ⏸ 最优后续路线 | 应用注册、管理员同意、Teams 侧载、Graph 全量可用；需要管理员配合 |
| Azure for Students | ⏸ 次优后续路线 | 学术验证、无需信用卡；可得 Entra 租户，能练应用注册、client credentials `/users`、delegated `/me`；但没有 Exchange/Teams 许可 |
| 本地 Agents Playground | ✅ 立即可用 | 官方明确不需要 M365 租户、Azure 订阅或应用注册 |

**当前决策：本地优先。**

先落地不依赖租户的工具链、环境核对与权限设计；所有需要租户的实测项统一标记「待租户」，不编造截图或调用输出。

## 2. 环境核对表

| 项目 | 要求 | 本机状态 |
| --- | --- | --- |
| 操作系统 | Windows 10/11 | Windows NT 10.0.26300.0 ✅ |
| .NET SDK | 10.0.x | 10.0.404 ✅ |
| Node.js | Teams CLI engines 要求 >= 22.12 | v24.11.0 ✅ 无需切换 |
| npm | 10+ | 11.6.1 ✅ |
| Agents Playground | `@microsoft/m365agentsplayground` | 0.2.30 ✅ |
| Teams CLI | `@microsoft/teams.cli`（命令 `teams`） | 3.1.0 ✅ |
| Graph Explorer | 浏览器访问 | 个人账号仅能验证 `/me` 基础资料 ⚠️ |
| Teams 自定义应用上传 | M365 账号 + 管理员开启开关 | ❌ 待租户 |

### 2.1 已执行的验证命令

```powershell
node -v                      # v24.11.0
npm -v                       # 11.6.1
agentsplayground --version   # 0.2.30
agentsplayground --help      # 输出 teamsapptester start 帮助
teams --version              # 3.1.0
teams login --help           # 有 login / logout / status / app / project
```

### 2.2 Teams CLI 验证

```text
teams --version       # 3.1.0
teams --help          # login / logout / status / app / project ...
teams login --help    # --device-code
```

`teams login` 需要 M365 工作或学校账号；当前没有租户，未执行登录，只验证了命令与帮助。
旧的 Agents Toolkit / TeamsFx（`atk`）链路已按计划弃用并卸载。

## 3. 待租户后：注册 Maintenance-M365 应用

> 以下参数已确定，但没有租户无法执行，状态保持「待租户」。

| 配置项 | 值 |
| --- | --- |
| 应用名称 | Maintenance-M365 |
| 支持的账户类型 | 仅此组织目录中的账户（单租户） |
| 重定向 URI | `http://localhost` |
| 公共客户端流 | 启用（Allow public client flows） |
| 客户端密钥 | 创建后存入环境变量 / 密钥管理，禁止提交仓库 |
| Delegated 权限 | `User.Read`、`Mail.Read` |
| Application 权限 | `User.Read.All` |
| 管理员同意 | 对 Application 权限必须授予 |

执行顺序（Entra 管理中心）：

1. Entra ID → 应用注册 → 新注册，选择「仅此组织目录中的账户」。
2. 身份验证 → 添加平台「移动和桌面应用程序」，重定向 URI 填 `http://localhost`，启用公共客户端流。
3. 证书和密码 → 新建客户端密码，立即复制保存。
4. API 权限 → Microsoft Graph → 添加 `User.Read`、`Mail.Read`（委托）与 `User.Read.All`（应用）。
5. 代表组织授予管理员同意。
6. 记录 Tenant ID 与 Client ID，写入本地环境变量（不要提交）。

## 4. 待租户后的 Graph 实测清单

| 项目 | 状态 | 说明 |
| --- | --- | --- |
| Graph Explorer `GET /me` | ⏸ 待租户 | 个人账号只能看基础资料，不作为交付证据 |
| Graph Explorer `GET /users` | ⏸ 待租户 | 需要租户与 `User.Read.All` |
| Graph Explorer `GET /me/messages` | ⏸ 待租户 | 需要 Exchange 邮箱与 `Mail.Read` |
| MSAL delegated 流程 | ⏸ 待租户 | 代码骨架见 [graph-permissions.md](graph-permissions.md) |
| client credentials `/users` | ⏸ 待租户 | 需要应用权限与管理员同意 |
| `teams login` | ⏸ 待租户 | 当前无租户，未执行登录 |
| Teams 侧载开关 | ⏸ 待租户 | 需管理员在 Teams 管理中心开启自定义应用上传 |
| 工单真实邮件 / 日历通知 | ⏸ 待租户 | 代码与 mock 测试已完成，见 [graph-integration.md](graph-integration.md) |
| 真实 SharePoint 归档 | ⏸ 待租户 | 代码、分片与 mock 测试已完成，见 [sharepoint-archive.md](sharepoint-archive.md) |

## 5. 追踪表

| 序号 | 任务 | 状态 | 证据 / 备注 |
| --- | --- | --- | --- |
| 1 | 核对 M365 开发者计划资格，确定租户路线 | ✅ | 本文第 1 节 |
| 2 | 装 Teams CLI（`@microsoft/teams.cli`） | ✅ | `teams --version` = 3.1.0 |
| 3 | 装 Agents Playground | ✅ | `agentsplayground --version` = 0.2.30 |
| 4 | 环境核对表 `docs/m365-setup.md` | ✅ | 本文件 |
| 5 | 注册 Maintenance-M365 应用 | ⏸ 待租户 | 参数见第 3 节 |
| 6 | 获取 Client ID / Tenant ID | ⏸ 待租户 | 依赖第 5 项 |
| 7 | Graph Explorer 跑 `/me`、`/users`、`/me/messages` | ⏸ 待租户 | 依赖第 6 项 |
| 8 | 写 MSAL delegated 流程 | ⏸ 待租户 | 流程与代码见 graph-permissions.md |
| 9 | client credentials 跑 `/users` | ⏸ 待租户 | 依赖第 6 项 |
| 10 | `teams login` + 侧载开关确认 | ⏸ 待租户 | 依赖第 6 项 |
| 11 | `docs/graph-permissions.md` | ✅ | 已提交 |
| 12 | README 章节 + PR | ✅ | README「Microsoft 365 / Teams 集成」 |
| 13 | GraphDemo 最小验证载体 | ✅ | `src/GraphDemo`：delegated / application 冒烟 |
| 14 | GraphDemo mock 测试 | ✅ | `dotnet test tests/GraphDemo.Tests`：12/12，无需租户 |
| 15 | Graph 服务层（`IGraphNotificationService` / NoOp / `GraphServiceClient` 封装） | ✅ | `src/Maintenance.Api/Graph`，默认 `Graph:Enabled=false` |
| 16 | 邮件 + 日历实现（`sendMail` / `events`，China Standard Time） | ✅ 代码 | fake handler 断言 URL / 收件人 / 主题 / 时区；真实调用待租户 |
| 17 | `RetryAfterHandler`（429 / 503，Retry-After / 指数退避） | ✅ | 4 个单元测试，含重试耗尽与非瞬时状态 |
| 18 | 分页 / `$select` 封装 + webhook validationToken | ✅ | `GraphEventReader` 两页分页测试；webhook 原样回显测试 |
| 19 | 工单创建钩子 + 通知失败降级 | ✅ | 通知异常时仍返回 201，默认注册 NoOp |
| 20 | Graph mock 测试总数 | ✅ | `Maintenance.Api.Tests` 42/42 + `GraphDemo.Tests` 12/12 |
| 21 | `$batch` 封装 + 测试 | ✅ | `GraphBatchReader`：POST /$batch 请求结构与响应解析 |
| 22 | 变更订阅创建 / 续订 / clientState / 去重 | ✅ 代码 | `GraphSubscriptionService` + webhook 校验；真实订阅待租户 |
| 23 | 权限文档同步 | ✅ | `graph-permissions.md` 补 `Mail.Send`、`Calendars.ReadWrite`、`Sites.Selected` |
| 24 | SharePoint 模型 / 配置 / NoOp / 解析 | ✅ | `SharePoint/`：site / drive / list 解析 + fake 测试 |
| 25 | 归档元数据 + HTML + 列表行 | ✅ | TicketId / Device / ClosedBy / ClosedAt / Status / FileCount / ArchiveUrl |
| 26 | 小文件上传 + 大文件分片 | ✅ | 4 MiB 阈值；createUploadSession + Content-Range（320 KiB 倍数） |
| 27 | 工单关闭钩子（幂等 / 失败降级） | ✅ | 关闭人来自 JWT；归档失败仍返回 200；重复关闭不重复归档 |
| 28 | SharePoint 权限方案（Sites.Selected / PnP） | ✅ 文档 | [sharepoint-archive.md](sharepoint-archive.md) |
| 29 | Graph / SharePoint mock 测试总数 | ✅ | `Maintenance.Api.Tests` 70/70 + `GraphDemo.Tests` 12/12 |
| 30 | 真实建库 / 上传 / 检索 / 权限授予 | ⏸ 待租户 | 需要 M365 租户与管理员同意 |
| 31 | 订阅周期续订 | ✅ 代码 | `GraphSubscriptionHostedService` 用 `PeriodicTimer` 每 5 分钟检查，失败记 Warning 下一轮重试 |
| 32 | Webhook fail-closed + 精确去重 | ✅ | 未配置 `WebhookClientState` 返回 503；key 含 `id` / `resourceData.id`，重复通知跳过 |
| 33 | SharePoint 归档 HTML + PDF + 附件 | ✅ 代码 | `IArchiveDocumentRenderer` + `ITicketAttachmentProvider`，`FileCount` 动态；真实 PDF / 附件归档待租户 |
| 34 | 已知限制记录 | ✅ 文档 | 订阅 / 去重状态仅进程内（多实例需持久化）；`TicketId` 租户侧需索引 |
| 35 | Teams CLI 3.1.0 验证 | ✅ | `teams --version` = 3.1.0；`teams status` = Not logged in（无租户） |
| 36 | teams-app/tab 工程（Vite + React + Fluent UI） | ✅ | `teams-app/tab`，`npm run dev` 监听 5173 |
| 37 | 登录 + 我的工单列表（调 18080） | ✅ 本地实测 | 浏览器截图 3 张，真实 API 数据 |
| 38 | API 联调（employee / admin / 401 / 403 / 409 / CORS） | ✅ 本地通过 | 见 [teams-app.md](teams-app.md) 第 4 节 |
| 39 | manifest + 图标 + package.zip | ✅ | manifest v1.17；`maintenance-tab.zip` 含 3 个文件；侧载待租户 |
| 40 | SSO 代码 + Entra 应用/权限文档 | ✅ 代码 | `teamsAuth.ts` 使用 `getAuthToken`；Token 校验与 SSO 登录待租户 |
| 41 | Teams Tab 文档 + Agents Playground 定位 | ✅ | [teams-app.md](teams-app.md)：Playground 是 Bot/Agent 工具，不是 Tab 宿主 |
| 42 | 真实 Teams 侧载 / SSO | ⏸ 待租户 | 需要 Teams 租户、Entra 应用与管理员同意 |
| 43 | TicketBot 工程（Agents SDK：Echo / 命令解析 / 回复分发） | ✅ 本地实测 | `tools/TicketBot`，`/api/messages` :3978，Playground `hello` → `Echo: hello` |
| 44 | `/ticket` 查询 + Adaptive Card（工单号/标题/设备/状态 + 打开工单按钮） | ✅ 本地实测 | 调 18080 真实 API；`Action.OpenUrl` 按钮可点 |
| 45 | Agents Playground anonymous 模式实测 | ✅ | `AGENTSSDK_ALLOW_ANONYMOUS=true`；截图见 [ticket-bot.md](ticket-bot.md) |
| 46 | 主动通知（ConversationReference + ContinueConversationAsync + 超时扫描） | ✅ 代码 + 单测 | 默认 `Proactive:Enabled=false`；真实 proactive 待租户 |
| 47 | TicketBot 离线单测 | ✅ | `tests/TicketBot.Tests` 34/34 |
| 48 | Copilot 扩展模型文档（声明式 agent / 技能 / MCP / 连接器 / WIQD） | ✅ | [copilot-plugin-model.md](copilot-plugin-model.md) |
| 49 | 真实 Teams / Copilot 渠道与 proactive 推送 | ⏸ 待租户 | 需要 Bot 注册、Entra 凭据与 M365 Copilot 许可 |
| 50 | 卡片按钮 URL 改为 Tab（`?ticket=`）+ Tab 定位 + 回归测试 | ✅ 本地实测 | 点击打开 `http://localhost:5173/?ticket={id}`，不再是 401 JSON |
| 51 | 本地三件套 E2E + 重新打包 App | ✅ | API 18080 + Tab 5173 + Bot 3978 + Playground；zip 根目录 `manifest.json` + `icons/` |
| 52 | 阶段二架构文档 | ✅ | [stage2-architecture.md](stage2-architecture.md)：数据流 / 权限 / 安全 / Tenant Day 清单 |
| 53 | 演示视频（5–8 分钟） | ⏸ 待录制 | 分镜与旁白 [demo-script.md](demo-script.md)；需本机图形界面录制 |
| 54 | 阶段二验收报告 + 复盘 + Week7–12 + tag | ✅ | [ACCEPTANCE_STAGE2.md](../ACCEPTANCE_STAGE2.md)；tag `v0.2-stage2-code` |
| 55 | Power Platform：Dataverse 初稿 + PAD 桌面流规格 | ✅ | [powerplatform-data-model.md](powerplatform-data-model.md) + 样例 CSV |
| 56 | Power Platform 全景 / 许可分级 / 环境与 ALM / 到期应对 | ✅ 文档 | [powerplatform-fundamentals.md](powerplatform-fundamentals.md) |
| 57 | Dataverse 四表模型 v2（`mnt_` 前缀 / 6 关系 / 4 业务规则 / 安全角色矩阵 / 审计） | ✅ 设计 | 云端落地待租户；见 [powerplatform-data-model.md](powerplatform-data-model.md) |
| 58 | PAD 脚本版日报（读 CSV → 日报） | ✅ 本地实测 | `samples/powerplatform/generate-daily-report.ps1` → 6/2/2/2/3/5；截图 `docs/images/pad-flow-working.png` |
| 59 | PAD 原生动作版 `TicketDailyReport`（34 动作） | ✅ 本地实测 | 筛选后计数 + For each + 两个 Switch + 追加写明细；输出 6/2/2/2/3/5；已清断点；截图 `docs/images/pad-flow-native.png` |
| 60 | PL-900 模块 1–2 笔记 + 20 题自测 | ✅ | [pl-900-notes.md](pl-900-notes.md) |
| 61 | 学习进度追踪表 Week1–13 | ✅ | Desktop 工作区 `学习进度追踪表.xlsx`（状态/学时/日期） |
| 62 | 真实云端 Dataverse / 试用环境 | ⏸ 待租户 | 2026-11-15 起 Developer Plan / Dataverse for Teams 不再新建 |
| 63 | PAD Excel 流 `HighPriorityOpenTickets`（读 xlsx → High 且未闭环 → CSV + 归档） | ✅ 本机实测 | 9 动作；输出 3 行（#1/#5/#7）+ 归档 `archive/tickets-2026-12-13.xlsx`；见 [pad-excel-flow.md](pad-excel-flow.md) |
| 64 | 本地 Dataverse v2 原型工程（.NET 10 + EF Core SQLite） | ✅ | `src/DataversePrototype`：四表 `mnt_*`、6 关系（Restrict / SetNull 近似）、种子 3 用户 + 8 工单 |
| 65 | 服务层 BR-01 / BR-02 / BR-03 + 历史 + 审批 | ✅ | ClosedAt 必填/关闭后锁定字段；InProgress 必填 Assignee；High+Open 生成 Pending 审批；写 `mnt_TicketHistory` |
| 66 | 最小 API（创建/更新/分配/状态/审批/查询 + X-Demo-User 角色范围） | ✅ 本机冒烟 | 18090；错误 ProblemDetails 400/401/403/404/409；`GET /api/tickets` 范围 8/4/5 |
| 67 | 原型测试（≥10，覆盖规则/历史/审批） | ✅ | `tests/DataversePrototype.Tests` 31/31；含模型关系测试与 WebApplicationFactory API 测试 |
| 68 | 原型文档 + README + CI | ✅ | [dataverse-prototype.md](dataverse-prototype.md)；CI 增加 Dataverse prototype tests |
| 69 | 追踪表 Week14 | ✅ | Desktop 工作区 `学习进度追踪表.xlsx` Week14 状态/学时/日期/备注 |
| 70 | v2.1 部门/BU 记录范围（列表/详情/历史/审批/写操作一致） | ✅ | `mnt_Ticket.mnt_Department`（创建时取报修人部门）；Employee 只看自己；Engineer 只看本部门 Open/InProgress；Admin 全部；种子范围 8/4/2 |
| 71 | v2.1 字段级权限（Employee 仅改自己未关闭工单 Title/Device） | ✅ | 改 Priority → 403；已关闭改 Title/Device → 409 BR-01 |
| 72 | v2.1 审批↔关闭联动 + Rejected 重发审批 | ✅ | Pending/Rejected 关闭 → 409；Approved 才能关闭；`POST /api/tickets/{id}/approvals/resubmit`（仅 Admin） |
| 73 | v2.1 High 降级取消审批 | ✅ | Admin 降 High→Medium/Low：清 `ApprovalRequired`、Pending→`Cancelled`、写历史，之后可按普通工单关闭 |
| 74 | 原型测试扩充（≥42） | ✅ | `tests/DataversePrototype.Tests` 51/51（Model 2 + Service 38 + API 11） |
| 75 | PAD ↔ API 对账脚本 | ✅ 本机实测 | `scripts/verify-pad-high-open.ps1`：CSV 1,5,7 与 API High+未闭环 1,5,7 一致，PASS |
| 76 | v2.1 文档 + PR + 追踪表 Week15 | ✅ | [dataverse-prototype.md](dataverse-prototype.md)、[powerplatform-data-model.md](powerplatform-data-model.md) §1.9、README、CI 绿；xlsx Week15 |
| 77 | v2.2 重开 High 工单必须重新审批 | ✅ | Admin 重开 High：清 `ClosedAt`、置 `ApprovalRequired=true`、新建 Pending 并写历史；旧审批保留审计；再次关闭 409 `approval_pending`，审批通过后可关闭；重开 Medium/Low 置 `ApprovalRequired=false` 可直接关闭 |
| 78 | v2.2 EF Core 迁移 | ✅ | `Microsoft.EntityFrameworkCore.Design`；`Data/Migrations`（InitialCreate + ModelSnapshot）入库；启动与测试改用 `Database.Migrate()`，不再用 `EnsureCreated`；空库迁移建四表/唯一索引/外键/`mnt_Version` |
| 79 | v2.2 乐观并发 | ✅ | `mnt_Ticket.mnt_Version` 并发令牌 + 请求可选 `Version`；同版本两个请求更新 → 一个 200、一个 409 `concurrency_conflict`，无静默覆盖 |
| 80 | v2.2 TicketNumber 并发 | ✅ | `Max+1` + 唯一索引冲突/SQLite 忙清理跟踪并重试（最多 8 次）；并发创建编号唯一，耗尽返回 409 `ticket_number_conflict` |
| 81 | v2.2 对账进 CI + 测试扩充 | ✅ | `PadCsvConsistencyTests` 读 CSV 与 API 比对 `1,5,7` 随 `dotnet test` 自动跑；`tests/DataversePrototype.Tests` 67/67（Model 2 + Service 38 + API 16 + Migration 1 + Reliability 9 + PadCsv 1） |
| 82 | v2.2 关闭 409 细分 + 文档 / PR / 追踪表 Week16 | ✅ | ProblemDetails `code`：`approval_pending` / `approval_rejected` / `approval_missing` / `concurrency_conflict` / `ticket_number_conflict`；[dataverse-prototype.md](dataverse-prototype.md)、[powerplatform-data-model.md](powerplatform-data-model.md) §1.9、README、CI 绿；xlsx Week16 |
| 83 | v2.3 最小审批工作台 `/demo.html` | ✅ | 原生静态页（无框架）：切换 admin/employee/engineer；High + 未闭环 `#1/#5/#7`；审批通过/驳回、关闭、重开、重新发起审批；结果区明确显示 409 子错误码；`/` 重定向 `/demo.html` |
| 84 | v2.3 一键演示脚本 | ✅ 本机实测 | `scripts/run-local-demo.ps1`：空库迁移启动 → `/health` → `/demo.html` 200 → PAD↔API 对账 PASS（1,5,7）→ 打印工作台地址；默认退出清理进程，`-KeepRunning` 保留（实测退出后 `/health` 仍 Healthy） |
| 85 | v2.3 P1 代码收尾：`/api/users` 范围收窄 | ✅ | Employee 只看自己（1）；Engineer 看本部门（admin、engineer）；Admin 全部（3）；服务层 3 测试 + API 测试覆盖 |
| 86 | v2.3 三张工作台截图 + 5 步演示脚本 | ✅ | `docs/images/demo-workbench-admin.png`、`demo-workbench-409-approval-pending.png`、`demo-workbench-closed.png`（Playwright + Edge 实测）；5 步演示写入 [dataverse-prototype.md](dataverse-prototype.md) §10 |
| 87 | v2.3 测试 / 文档 / PR / 追踪表 Week17 | ✅ | `tests/DataversePrototype.Tests` 73/73（Model 2 + Service 41 + API 19 + Migration 1 + Reliability 9 + PadCsv 1）；[dataverse-prototype.md](dataverse-prototype.md) v2.3、README、CI 绿；xlsx Week17 |
| 88 | OpsDesk 核心定稿 ADR | ✅ | [docs/adr/0001-core-backend.md](adr/0001-core-backend.md)：`DataversePrototype` 升级 OpsDesk 为 System of Record；Maintenance.Api 降为 v0/M365 预研；备选与代价；Brief 同步 |
| 89 | OpsDesk 真实登录（JWT/PBKDF2） | ✅ | 复用 Maintenance.Api 的 JwtOptions/JwtTokenService/IPasswordHasher/AuthService 思路；`MntUser` 加 `mnt_PasswordHash`（迁移 `AddUserPasswordHash`，EmployeeNo 兼登录名）；`POST /api/auth/login` 发 JWT；所有 `/api/*` 需 Bearer；`/health`、登录、`/demo.html` 匿名；`X-Demo-User` 已移除 |
| 90 | 工作台最小登录 + 重新截图 | ✅ | `/demo.html` 登录框（用户名/密码）→ JWT 存 `sessionStorage` → 请求带 `Authorization: Bearer`；退出清空；原审批/关闭/重开/409 展示保留；登录后重截三张 `docs/images/demo-workbench-*.png`；浏览器实测 admin/employee 角色范围 |
| 91 | 业务分析初稿 | ✅ | [docs/business-analysis.md](business-analysis.md)：背景/干系人、AS-IS→TO-BE、角色权限矩阵、BR-01~04/AC-01~07、KPI 口径、非功能、验收口径、风险与未决 |
| 92 | 测试不退化（≥85）+ CI | ✅ | 原型测试 86/86（原 73 个行为测试全部保留并按认证契约适配 + AuthTests 13 个登录/401/403/角色/工作台契约）；全解决方案 202/202；CI 绿；一键演示脚本自动生成临时 JWT 密钥并通过 JWT 登录对账 |
| 93 | OpsDesk 品牌与边界 + 追踪表 Week19 | ✅ | README 首屏改为 OpsDesk（`src/DataversePrototype` 暂用路径；Maintenance.Api/Teams 作为 v0/M365 附录；无 M365 依赖）；追踪表 Week19；PR |
| 94 | Week20 项目/品牌统一改名 | ✅ | rename-only commit：`src/DataversePrototype` → `src/OpsDesk.Api`、`tests/DataversePrototype.Tests` → `tests/OpsDesk.Tests`、命名空间 `OpsDesk.Api`/`OpsDesk.Tests`、`DotNetM365Learning.sln`、CI、`scripts/run-local-demo.ps1`、DB `opsdesk.db`、docs；旧 `Maintenance.Api` 未改；改名后 86/86 与一键演示 PASS |
| 95 | Week20 工作台产品化 + 新截图 | ✅ | 仪表概览（High 未闭环/需审批/可见工单/角色范围）、角色操作说明、Admin「导出 CSV」按钮、401 过期提示；Playwright+Edge 实测 `STAT_HIGH=3/STAT_APPROVAL=3/STAT_VISIBLE=8`、employee 4 条按钮禁用；截图 `docs/images/opsdesk-admin-dashboard.png`、`opsdesk-approval-409.png`、`opsdesk-employee-view.png` |
| 96 | Week20 OpenAPI / Scalar | ✅ | `Microsoft.AspNetCore.OpenApi` 10.0.15 + `Scalar.AspNetCore` 3.3.0（本机 NuGet 缓存可用）；`/openapi/v1.json` 匿名 200（`OpsDesk API` + `Bearer` JWT securityScheme/securityRequirement）、`/scalar/v1` 匿名 200 HTML；`/api/*` 仍 Bearer |
| 97 | Week20 CSV 导出接口 | ✅ | `GET /api/exports/tickets.csv`（仅 Admin；`status`/`priority`/`department` 过滤；10 列固定表头含 `department`/`approvalRequired`；UTF-8 BOM；`Content-Disposition`）；401/403/表头/8 行排序/过滤/CSV 转义/PAD `1,5,7` 兼容测试覆盖 |
| 98 | Week20 业务分析补充 + 文档 | ✅ | [business-analysis.md](business-analysis.md) §6.1 导出字段 ↔ KPI ↔ PAD 列映射 + Week20 变更；README、ADR-0001、[dataverse-prototype.md](dataverse-prototype.md) v2.5 同步 |
| 99 | Week20 测试 / CI / 追踪表 | ✅ | `tests/OpsDesk.Tests` **95/95**（Auth 14 + Export 8 新增；原 86 全部保留）；全解决方案 **211/211**；`run-local-demo.ps1` 改名后 PASS；CI 三 job 绿；PR 合并；追踪表 Week20 |
| 100 | Week21 实时导出脚本 | ✅ | 新增 `scripts/export-opsdesk-tickets.ps1`：admin 登录 JWT → `GET /api/exports/tickets.csv` → `exports\opsdesk-tickets.csv`（10 列/8 行，UTF-8 BOM，823 字节，校验表头/行数，不落密钥）；`-KeepExisting` 可跳过重新导出并校验现有文件；`.gitignore` 增加 `exports/` |
| 101 | Week21 日报流读实时导出 | ✅ | `TicketDailyReport` 第 1 个 CSV 读取改读 `exports\opsdesk-tickets.csv`；全新种子下输出 `daily-report-2026-12-13.md` 仍为 6/2/2/2/3/5 + 6 行明细（#2/#4/#5/#6/#7/#8）；截图 `docs/images/opsdesk-pad-daily-live.png` |
| 102 | Week21 高优先级 CSV 流 + 归档 | ✅ | 新建 `HighPriorityOpenTickets_Live` 读同一导出，输出 `high-priority-open-2026-12-13.csv`（10 列/3 行 1,5,7）+ 归档 `archive\opsdesk-tickets-2026-12-13.csv`；旧 Excel 流 `HighPriorityOpenTickets` 保留作 Week14 v1 证据；截图 `docs/images/opsdesk-pad-high-live.png` |
| 103 | Week21 编排与校验 | ✅ | `run-local-demo.ps1` 升级 5 步（STEP 5 JWT 登录导出，默认导出后停 API，`-KeepRunning` 保留；PAD 仍桌面手动运行）；新增 `scripts/verify-pad-live.ps1` 校验导出/日报/高优先级/归档并输出 `PAD_LIVE: PASS` |
| 104 | Week21 文档与证据 | ✅ | 新增 `docs/opsdesk-pad-e2e.md`（数据流/命令/预期数字/动作清单/限制）；README、业务分析（§6.1/自动化分析/Week21 变更）、`dataverse-prototype.md`、`pad-excel-flow.md` 更新；PAD 输出与归档入库、旧样例不覆盖 |
| 105 | Week21 回归与 CI | ✅ | `tests/OpsDesk.Tests` **95/95**、全解决方案 **211/211** 保持；CI 三 job 绿；PAD GUI 与 `exports/` 不进 CI；追踪表 Week21 |
| 106 | Week22 种子开关 | ✅ | `PrototypeSeeder.Seed(db)` 改为 `Seed:DemoUsers`（env `Seed__DemoUsers`）控制：Development 默认写入演示账号/8 工单，Production 默认不写、仅显式 `true` 才写；`run-local-demo.ps1` 与本地 compose 显式开启并注明“仅本地演示”；启动日志打印开关状态（不含密钥/口令）；测试覆盖 Production 默认/显式 true/Development 默认 |
| 107 | Week22 OpenAPI/Scalar 开关 | ✅ | `OpenApi:Enabled`（env `OpenApi__Enabled`）控制 `/openapi/v1.json` 与 `/scalar/v1`：Development 默认开启、Production 默认关闭；测试覆盖开/关（Production 默认 404 且 `/health` 200、显式 true 200、Development 显式 false 404） |
| 108 | Week22 登录限流 | ✅ | `AddRateLimiter` 策略 `login`：按 IP 固定窗口 5 次/分钟、超限 429 ProblemDetails `code=rate_limited` + `Retry-After`；`/api/auth/login` 挂策略；不做永久锁定/账号枚举；测试：4 次失败 401 + 第 5 次正确 200 + 第 6 次 429 |
| 109 | Week22 事务边界（P1） | ✅ | 审计结论：`TicketService` 各写操作均为单次 `SaveChangesAsync`（含 `CreateAsync` 重试循环），EF 隐式事务已保证原子性，不拆显式事务；补失败原子性测试（关闭 Pending High 被 409 拒绝后 Version/Status/ClosedAt/History/Approval 均不变）；写入 [opsdesk-ops.md](opsdesk-ops.md) §4.4 |
| 110 | Week22 容器化 + CI smoke | ✅ | 新增 `Dockerfile.opsdesk`（多阶段 sdk/aspnet 10.0、非 root `app` UID 1654、curl healthcheck、`/app/data` chown、不打包密钥）与 `docker-compose.opsdesk.yml`（Production + 显式 Seed/OpenApi 仅本地、18090:8080、命名卷 `opsdesk-data`、`JWT_SIGNING_KEY` 必填）；`.dockerignore` 加 `exports/archive`；CI 新增 `opsdesk-docker` job（config/build/非 root/healthy/登录导出 8 行/OpenAPI/重启后 tickets=8），既有 Maintenance Docker job 不变；本机无 Docker 以 CI 为准 |
| 111 | Week22 文档/测试/追踪表 | ✅ | 新增 [opsdesk-ops.md](opsdesk-ops.md)（本地 vs Docker、环境变量、数据卷/重置、安全边界、事务审计、验证记录）；README、业务分析 v1.2、`dataverse-prototype.md` v2.6 同步；`tests/OpsDesk.Tests` **103/103**（新增 `OpsHardeningTests` 8）、全解决方案 **219/219**；`run-local-demo.ps1` 与 `verify-pad-live.ps1` 仍 PASS；追踪表 Week22 |
| 112 | Week23 新版前端工程 | ✅ | 新建 `apps/opsdesk-web`（React 19.3.1 + TypeScript 7.0.2 + Vite 8.4.2 + Fluent UI 9，不引入 Ant Design/MUI；图表纯 CSS/SVG）；`base=/app/`；dev 端口 5174 代理 `/api`、`/health` → `http://127.0.0.1:18090`；`npm run build` 输出 `src/OpsDesk.Api/wwwroot/app`（已 gitignore）；`package.json` 锁 vite 8.4.2 + `overrides` rolldown 1.4.0 修复 Windows 原生绑定损坏，提交 `package-lock.json` |
| 113 | Week23 认证 + App Shell | ✅ | 登录页（JWT/PBKDF2 登录、演示账号填入、错误/过期提示、`/demo.html` 保底链接）；会话 `sessionStorage`（`opsdesk_app_session`，过期清理）；401 清会话回登录并提示；退出清会话；App Shell 左侧导航（仪表盘/工单/审批队列仅 Admin/导出与报表）、顶部当前用户与角色、响应式抽屉、统一设计 token |
| 114 | Week23 业务页面 | ✅ | 仪表盘 KPI（High 未闭环 3 / 待审批 3 / 可见 8 / 已关闭 3）、状态/优先级分布条形图、近期工单、待审批队列；工单列表状态/优先级/部门/关键字筛选、排序、6 条/页分页、空态/错态、≤700px 卡片；详情基础信息/审批记录/历史时间线/版本/负责人，Admin 审批/驳回/关闭/重开/重新发起，409 子错误码中文可读；审批队列 Admin 带意见通过/驳回后自动刷新；导出与报表 Admin 导出 CSV、High+未闭环 `#1/#5/#7`、PAD 三步演示 |
| 115 | Week23 产品状态与可访问性 | ✅ | skeleton（页面/列表）、空态、页面错态与操作错误横幅、toast（`Toast` 带 `data-testid="app-toast"`）、确认弹窗（`#dialog-confirm`/`#dialog-comment`）、按钮禁用原因（`title` + `action-hint`）、`:focus-visible` 键盘聚焦、390×844 移动端无横向溢出 |
| 116 | Week23 后端托管 + 容器 + CI | ✅ | `Program.cs` 精确路径中间件 `/app` → 302 `/app/`（避免循环），新增 `ApiTests.AppRoute_RedirectsToTrailingSlashForStaticShell`；`Dockerfile.opsdesk` 新增 `node:24-alpine` web-build 阶段（`npm ci` + `npm run build`，SDK 阶段复制产物）；`.dockerignore` 排除 `node_modules`/`tsbuildinfo`/`wwwroot/app`；CI 新增 `opsdesk-web` job（OpsDesk Web Build，`npm ci` + `npm run build` + artifact `opsdesk-web`），`opsdesk-docker` 冒烟 `/app/` 含 `<div id="root">`；`/demo.html` 保底不变 |
| 117 | Week23 E2E + 截图 | ✅ | 新增 `scripts/run-web-e2e.ps1`（构建前端/API → 临时种子库 Production API + 显式 Seed/OpenApi 开关 + 随机 JWT → Playwright 本机 Edge → 清理）与 `apps/opsdesk-web/e2e/opsdesk-web.e2e.mjs`：`WEB_E2E: PASS (30 checks)`（登录 → Dashboard → 筛选/空态 → 关闭被 409 拦截 → 审批 → 关闭 → 重开 → CSV 导出校验 → 审批队列自动刷新 → 390px → employee 只读 → 无异常）；修复 toast 退场期间整页截图空白（等待 `app-toast` detached）；10 张截图 `docs/images/opsdesk-web-*.png` |
| 118 | Week23 文档/测试/追踪表 | ✅ | 新增 [opsdesk-web.md](opsdesk-web.md)；README、业务分析 v1.3、`dataverse-prototype.md` v2.7、`opsdesk-ops.md` 同步；`tests/OpsDesk.Tests` **104/104**、全解决方案 **220/220**；`run-local-demo.ps1`（RECONCILE/EXPORT PASS）与 `verify-pad-live.ps1`（`PAD_LIVE: PASS`）回归通过；追踪表 Week23 |
| 119 | Week24 干净克隆 `/app/` 修复 | ✅ | `scripts/run-local-demo.ps1` 升级为 6 步：STEP 1/6 自动 `npm ci`（缺 `node_modules` 时）+ `npm run build`，STEP 4/6 同时校验 `/demo.html` 与 `/app/` 200（`APP: .../app/ -> HTTP 200 (root div)`），新增 `-SkipWebBuild` 回退 `/demo.html`；删除本机 `wwwroot/app` 产物后回归 PASS；README/`dataverse-prototype.md` §8/`opsdesk-web.md`/`opsdesk-ops.md` 同步 |
| 120 | Week24 架构文档 | ✅ | 新增 [architecture.md](architecture.md)：Context、容器/组件、ER、登录→请求鉴权、High 审批↔关闭↔重开、导出→PAD→校验、状态机、安全设计、一致性与故障、部署（本地/Docker/CI 5 job）、可观测性、测试策略、已知边界（含 Mermaid 图） |
| 121 | Week24 ADR 0002–0004 | ✅ | 新增 [0002-auth-jwt-demo-seed.md](adr/0002-auth-jwt-demo-seed.md)、[0003-pad-export-contract.md](adr/0003-pad-export-contract.md)、[0004-local-first-docker-security.md](adr/0004-local-first-docker-security.md)：Context/Decision/Alternatives/Consequences/Status |
| 122 | Week24 演示脚本 + 视频 | ✅ | 新增 [opsdesk-demo-script.md](opsdesk-demo-script.md)（分镜表/完整旁白/录制检查清单/真实性说明）与真实演示视频 `docs/demo/opsdesk-demo.mp4`（1280×720，约 4 分 36 秒，真实应用画面 + 中文字幕 + 中文 TTS 旁白，封面 `docs/images/opsdesk-demo-cover.png`）；不伪造云端/Teams/PAD 自动运行 |
| 123 | Week24 面试指南 + 简历 bullet | ✅ | 新增 [interview-guide.md](interview-guide.md)：30 秒/2 分钟/5 分钟讲法、20 个高频追问与诚实回答、设计取舍速查、边界声明、数字核对表、现场演示预案（含 `/demo.html` 回退）、Tenant Sprint、4 条简历 bullet 与作品集摘要 |
| 124 | Week24 文档/测试/追踪表 | ✅ | README 增加作品速览/视频封面/文档入口与 Week24 变更；业务分析 v1.4、`dataverse-prototype.md` v2.8（§8 6 步 + §13 Week24）、`opsdesk-ops.md` 同步；`tests/OpsDesk.Tests` **104/104**、全解决方案 **220/220** 保持；`verify-pad-live.ps1` PASS；追踪表 Week24；tag `v1.0-opsdesk` |
| 125 | Week24 多角色演示账号 + 种子重构 | ✅ | `PrototypeSeeder` 扩至 8 个多角色/多部门演示账号（2 Admin：`admin`/`admin2`；3 Engineer：`engineer`/`engineer2`/`engineer3`；3 Employee：`employee`/`employee2`/`employee3`，覆盖 Facility / Production / Logistics）；新增 `SeedRichDemo`（`Seed__DemoProfile=rich`）在 base `#1–#8` 上幂等追加 `#9–#24` 共 24 条（状态 10/6/8、优先级 12/7/5、部门 9/10/5、审批 6 Pending/4 Approved/1 Rejected）；登录限流 `Auth:LoginRateLimit:PermitLimit` 可配置（默认仍 5、`<=0` 回退 5）；测试 `RichDemoSeedTests` 3 + 可配置限流 1 |
| 126 | Week24 一键启动 + 登录页 8 账号 | ✅ | 新增 `scripts/start-opsdesk.ps1`（`-Fresh`/`-RichDemo`/`-NoBrowser`/`-SkipWebBuild`/`-Port`/`-DataDir`，默认持久化 DB `%LOCALAPPDATA%\OpsDesk\opsdesk.db`，仅本地演示开关、登录限流设 100）与根目录 `start-opsdesk.cmd`/`start-opsdesk-demo.cmd`；`run-local-demo.ps1 -RichDemo`（profile=rich、STEP 5 调 `verify-rich-demo.ps1` 输出 `MULTI_ROLE: PASS`、STEP 6 导出 24 行/2347 bytes/BOM）；登录页 8 账号两列布局 + `-RichDemo` 提示（1280×720 与 390px 无溢出） |
| 127 | Week24 多角色回归 + 边界 | ✅ | `tests/OpsDesk.Tests` **108/108**、全解决方案 **224/224**；`run-local-demo.ps1` base（RECONCILE/EXPORT PASS）与 `-RichDemo`（MULTI_ROLE/EXPORT PASS）均 PASS；`verify-pad-live.ps1` → `PAD_LIVE: PASS`；`run-web-e2e.ps1` 30 checks；UI 抽检（`employee2` 5 条、`engineer3` 4 条、`admin2` 24 条/待审批 6 条）；演示视频、10 张截图与 PAD 输出仍对应 base 8 条（未重录，文档注明） |
| 128 | Week24 文档 + PR + 追踪表（多角色补充） | ✅ | README、`docs/dataverse-prototype.md` v2.9、`docs/business-analysis.md` v1.5、`docs/architecture.md`、`docs/opsdesk-web.md`、`docs/opsdesk-ops.md`、`docs/interview-guide.md`、`docs/opsdesk-demo-script.md`、`docs/opsdesk-pad-e2e.md`、`docs/adr/0002`、`0004` 同步；PR 合并、CI 5 job 绿；tag `v1.1-opsdesk`；追踪表 Week24 备注更新 |

> 说明：Week21 OpsDesk ↔ PAD 实时闭环——`export-opsdesk-tickets.ps1` 导出实时 CSV，PAD 日报流与 `HighPriorityOpenTickets_Live` 改读实时导出并归档，`run-local-demo.ps1` 5 步编排，`verify-pad-live.ps1` 校验 `PAD_LIVE: PASS`；PAD 桌面 GUI 仍手动运行、不假装一键自动。71 个 v0 测试与 95 个 OpsDesk 测试全绿（合计 211），PL-900/视频/云租户仍后置。
>
> 说明：Week22 OpsDesk 运维加固——`Seed__DemoUsers` / `OpenApi__Enabled` 安全开关（Development 默认开、Production 默认关，本地 compose/一键脚本显式开）；`/api/auth/login` 按 IP 5 次/分钟限流（429 `rate_limited`）；事务边界审计确认为单次 `SaveChangesAsync` 隐式事务并补原子性测试；新增 `Dockerfile.opsdesk` + `docker-compose.opsdesk.yml`（非 root、healthcheck、数据卷、JWT 环境变量）与 CI `OpsDesk Docker Build / Smoke` job（本机无 Docker，以 CI 为准）；测试 103/219；`docs/opsdesk-ops.md`。功能冻结，PL-900/视频/云租户仍后置。
>
> 说明：Week23 新版 OpsDesk Web 前端——新增 `apps/opsdesk-web`（React 19 + TypeScript + Vite 8 + Fluent UI 9），构建产物输出到 `src/OpsDesk.Api/wwwroot/app`（gitignore）并由 API 同源托管 `/app/`（hash 路由，`/app` → `/app/` 重定向，`/demo.html` 保底）；登录/仪表盘/工单列表/详情/审批队列/导出报表 + skeleton/空态/错态/toast/确认弹窗/禁用原因/390px；Playwright E2E 30 checks + 10 张截图；CI 新增 `OpsDesk Web Build` job，Docker 多阶段加 Node 前端构建与 `/app/` 冒烟；测试 **104/220**；`docs/opsdesk-web.md`。PL-900/作品文档/演示视频/云租户仍后置。
>
> 说明：Week24 作品化收口——修复干净克隆体验（`run-local-demo.ps1` 6 步：STEP 1/6 自动构建前端、STEP 4/6 校验 `/demo.html` 与 `/app/` 200，`-SkipWebBuild` 回退 `/demo.html`）；新增 `docs/architecture.md`、ADR 0002–0004、`docs/opsdesk-demo-script.md`、真实演示视频 `docs/demo/opsdesk-demo.mp4`（约 4 分 36 秒，中文旁白+字幕）、`docs/interview-guide.md`（讲法/20 问/边界/Tenant Sprint/简历 bullet）；测试保持 **104/220**、CI 5 job；tag `v1.0-opsdesk`。PL-900 模块 3–4 与真实租户仍后置。
>
> 说明：Week24 多角色丰富演示档补充——保留 base 8 条基线不动，演示账号扩为 8 个（2 Admin / 3 Engineer / 3 Employee，覆盖 Facility/Production/Logistics），新增 `Seed__DemoProfile=rich`（`run-local-demo.ps1 -RichDemo` / `start-opsdesk.ps1 -RichDemo`）追加 `#9–#24` 共 24 条跨部门工单，登录限流改为可配置（默认仍 5，本地演示脚本设 100），登录页扩为 8 账号两列布局，新增 `verify-rich-demo.ps1` 与 `RichDemoSeedTests`；测试 **108/224**，base 与 rich 脚本、PAD 校验、E2E 30 checks 均通过；演示视频/截图/PAD 输出仍对应 base 8 条（未重录，文档注明）；tag `v1.1-opsdesk`。PL-900 模块 3–4 与真实租户仍后置。

## 6. 安全注意

- 客户端密钥只放环境变量或本机密钥管理，`.env` 已被 `.gitignore` 忽略。
- 使用最小权限：先 `User.Read`，需要邮件再加 `Mail.Read`，需要后台遍历用户才加 `User.Read.All`。
- Application 权限必须管理员同意，且客户端密钥泄露后可代表应用访问全租户数据，务必及时轮换。
- 个人 Microsoft 账号无法替代 M365 开发租户，不要尝试用个人账号绕过管理员同意。
