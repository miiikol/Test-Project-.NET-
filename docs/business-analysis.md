# OpsDesk 业务分析（v1.5，Week24 补充：多角色丰富演示档）

- 日期：2026-12-16（Week19 初稿；Week20 导出字段映射；Week21 PAD 实时闭环；Week22 运维与安全加固；Week23 新版 Web 前端；Week24 作品化收口与多角色丰富演示档补充）
- 范围：设备维保工单闭环平台 OpsDesk（核心 API：`src/OpsDesk.Api`，Week20 起统一命名；新版前端：`apps/opsdesk-web`，Week23 起托管在 `/app/`）
- 状态：初稿 + Week20–24 补充；作品文档/视频/面试指南已补齐（[architecture.md](architecture.md)、[ADR-0001–0004](adr/0001-core-backend.md)、[opsdesk-demo-script.md](opsdesk-demo-script.md)、[interview-guide.md](interview-guide.md)）；演示账号扩至 8 个（2 Admin / 3 Engineer / 3 Employee）并新增 `-RichDemo` 丰富演示档（24 条跨部门工单）
- 关联：[FINAL_PROJECT_BRIEF.md](../FINAL_PROJECT_BRIEF.md)、[ADR-0001](adr/0001-core-backend.md)、[docs/dataverse-prototype.md](dataverse-prototype.md)、[docs/opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)、[docs/opsdesk-ops.md](opsdesk-ops.md)、[docs/opsdesk-web.md](opsdesk-web.md)、[docs/architecture.md](architecture.md)、[docs/interview-guide.md](interview-guide.md)

## 1. 业务背景与目标

设备科每天处理 30–50 张维修工单。当前靠电话、邮件与 Excel 登记，存在：

- **漏单与重复报修**：报修信息散落在聊天/邮件，无人对未闭环工单负责；
- **高优先级缺审批**：高温、渗漏、配电等高风险维修缺少审批把关，先干后补；
- **无审计**：谁分配、谁处理、谁关闭、何时审批说不清；
- **统计靠手工**：当日新建/关闭/未闭环与高优先级清单需人工汇总，易错；
- **范围与权限模糊**：员工能看到别人工单，工程师跨部门操作，管理员无统一视图。

**OPSDesk 目标**：用一套可审计、可复现的工单闭环系统承载“报修 → 分配 → 处理 → 审批 → 关闭 → 重开/复审 → 日统计与高优先级清单”全流程，并提供本地可演示的工作台与自动化日报接入。

## 2. 干系人与角色

| 干系人 | 角色（系统内） | 关注点 | 系统诉求 |
| --- | --- | --- | --- |
| 报修员工（如张伟，Production） | Employee | 报修后能改标题/设备、能看到进度 | 只能看/改自己的工单；不能改优先级、不能审批/关闭 |
| 维修工程师（如李强，Facility） | Engineer | 接单、更新处理进度 | 只看本部门 Open/InProgress；可分配/改状态；不能关闭/审批/重开/降级 High |
| 设备科管理员（如王敏，Facility） | Admin | 合规关闭、审批、退回重审、范围全景、日报 | 全部工单；审批通过/驳回/重发、关闭、重开、High 降级取消审批、用户范围全量 |
| 设备科负责人（业务干系人，无登录角色） | — | 当日闭环、审批合规、高优先级积压 | 需要日报（PAD）与高优先级未闭环清单（CSV/归档） |
| 审计/管理者（间接干系人） | — | 历史可追溯 | 每次创建/分配/状态变更/审批/关闭/重开都有历史记录 |

## 3. AS-IS → TO-BE

### 3.1 AS-IS（现状）

```text
员工发现故障 → 电话/微信/邮件报修 → 工程师口头接单 → Excel 手工登记
  → 关闭时口头确认 → 管理员凭记忆判断高风险是否可关
  → 每日手抄汇总「新建/关闭/未闭环/高优先级」
问题：漏单；High 维修无审批留痕；关闭时间与审批历史不可查；统计口径不统一；权限范围靠自觉。
```

### 3.2 TO-BE（目标流程）

```text
员工登录 OpsDesk 工作台报修（标题/设备/优先级；自动归属部门）
  → 工程师在本部门范围接单/分配、推进处理中（BR-02：InProgress 必须有负责人）
  → High + Open 自动触发审批（BR-03：Pending）
      ├─ Admin 通过 → 允许关闭
      ├─ Admin 驳回 → 禁止关闭（409 approval_rejected），可重新发起审批
      └─ Admin 降级 High→Medium/Low → 取消待审批（Cancelled），按普通工单关闭
  → Admin 关闭（409 细分：approval_pending / approval_rejected / approval_missing；关闭后锁定关键字段）
  → 关闭后发现新问题 → Admin 重开 High：自动新建 Pending（旧审批留审计），再次关闭须重新审批；重开 Medium/Low 可直接关闭
  → Admin JWT 导出 GET /api/exports/tickets.csv → exports\opsdesk-tickets.csv（Week21 已实现）
  → PAD 读实时导出生成日报（6/2/2/2/3/5 + 6 行明细）与高优先级未闭环清单（#1/#5/#7）
  → 归档导出源文件 archive\opsdesk-tickets-2026-12-13.csv（verify-pad-live.ps1 验收 PASS）
  → 本地附件/通知归档仍为后续项（M365 作为 Stretch）
```

## 4. 角色与权限矩阵

| 能力 | Employee | Engineer | Admin |
| --- | --- | --- | --- |
| 登录（EmployeeNo + 密码 → JWT） | ✅ | ✅ | ✅ |
| 查看工单列表/详情/历史/审批 | 仅自己创建 | 本部门（Facility）+ `Open/InProgress` | 全部 |
| 创建工单 | 仅为自己 | 可（默认自己） | 可（可指定报修人） |
| 修改 Title / Device | 仅自己未关闭 | 本部门未关闭 | 全部未关闭 |
| 修改 Priority | ❌ 403 | 本部门内可（不可降级 High） | 可（含 High 降级取消审批） |
| 分配负责人 | ❌ 403 | 本部门内 | ✅ |
| 状态流转 Open/InProgress | ❌ 403 | 本部门内 | ✅ |
| 关闭 | ❌ 403 | ❌ 403 | ✅（受审批 gate 与 BR-01 约束） |
| 审批通过/驳回、重新发起审批 | ❌ 403 | ❌ 403 | ✅ |
| 重开（Closed → Open/InProgress） | ❌ | ❌ | ✅（High 重新审批） |
| `GET /api/users` | 仅自己 | 本部门用户 | 全部 |
| `GET /api/exports/tickets.csv` | ❌ 403 | ❌ 403（后续可评估本部门范围） | ✅（全部范围，支持 `status` / `priority` / `department` 过滤） |

> 范围以 `mnt_Ticket.mnt_Department`（创建时取报修人部门）为近似；统一由服务层 `ApplyScope` / `CanView` 判定，列表、详情、历史、审批与写操作一致；JWT 只负责认证与身份映射，权限规则仍在服务层（双保险）。

## 5. 业务规则（与测试对应）

| 编号 | 规则 | 触发条件 | 结果 |
| --- | --- | --- | --- |
| BR-01 | 关闭必填 `ClosedAt`；关闭后锁定关键字段 | 状态 → Closed | 未传 `ClosedAt` 自动取 UTC；已关闭后改标题/设备/优先级/负责人 → 409 |
| BR-02 | 处理中必须有负责人 | 状态 → InProgress 且无 `Assignee` | 400 |
| BR-03 | 高优先级自动审批 | `Priority=High` 且 `Status=Open`（创建或升级） | `ApprovalRequired=true`，生成 Pending 审批（已有 Pending 不重复） |
| BR-04 | 仅 Admin 可重开；High 重开必须重新审批 | Closed → Open/InProgress | 清 `ClosedAt`；High：置 `ApprovalRequired=true`、新建 Pending、写历史（旧审批留审计）；Medium/Low：`ApprovalRequired=false` |
| AC-01 | 审批↔关闭联动 | `ApprovalRequired=true` 且状态 → Closed | 最新审批必须 `Approved`；否则 409 细分 `approval_pending` / `approval_rejected` / `approval_missing` |
| AC-02 | 驳回后重发审批 | 最新审批为 `Rejected` | 仅 Admin 可重发为新的 `Pending` 并写历史；Pending/Approved/无需审批/已关闭拒绝 |
| AC-03 | High 降级取消审批 | Admin 将 High 降为 Medium/Low | 清 `ApprovalRequired`，Pending → `Cancelled`（写 `DecidedAt`）并写历史；之后可按普通工单关闭 |
| AC-04 | 乐观并发 | 写请求 Version 过期或 EF UPDATE 影响 0 行 | 409 `concurrency_conflict`，不静默覆盖；成功写操作 `mnt_Version++` |
| AC-05 | 工单编号并发 | 并发创建撞 `TicketNumber` 唯一索引或 SQLite 写锁忙 | 清理跟踪后重试（最多 8 次）；耗尽 409 `ticket_number_conflict` |
| AC-06 | 认证与错误契约 | 未携带/无效/过期 Bearer；登录失败 | 401 ProblemDetails（`WWW-Authenticate: Bearer`）；登录失败统一“用户名或密码错误”（`invalid_credentials`），不暴露账号是否存在 |
| AC-07 | 审计轨迹 | 创建/分配/状态变更/审批/更新/降级/重开 | 写入 `mnt_TicketHistory`（动作 + 操作人 + 时间 + 备注） |

## 6. KPI 与度量口径（建议）

| KPI | 定义 | 数据来源 | 目标/用途 |
| --- | --- | --- | --- |
| 当日新建工单数 | 创建时间在报告日的工单数 | `mnt_Ticket.CreatedAt` / PAD 日报 | 观察报修量（样例 2026-12-13 为 6） |
| 当日关闭数 | `ClosedAt` 在报告日的工单数 | `mnt_Ticket.ClosedAt` / 日报 | 观察当日产能（样例为 3） |
| 当日关闭率 | 当日关闭数 ÷ 当日新建数 | 日报 | 衡量当天处理效率，持续偏低需查积压原因 |
| 未闭环累计 | `Open + InProgress` 的工单数 | 日报 | 积压规模（样例为 5） |
| High 未闭环清单 | `Priority=High` 且 `Status!=Closed` 的工单 | API + PAD CSV 对账（期望 #1/#5/#7） | 高风险事项每日曝光、防止漏单 |
| 平均关闭时长 | `ClosedAt - CreatedAt` 的均值（按优先级/部门分组） | CSV 导出 `createdAt` + `closedAt`（Week20 已提供） | 评估处理 SLA 与资源瓶颈 |
| 审批等待时长 | `Approved/Rejected` 的 `DecidedAt - CreatedAt` | `mnt_Approval` 聚合（尚未进入 CSV 导出，Week21+ 可扩展列） | 衡量审批是否成为瓶颈 |
| High 未闭环占比 | High 未闭环 ÷ 全部未闭环 | 日报/CSV 导出 `priority` + `status` | 风险结构指标 |
| 驳回后重审次数 | 同一工单 Rejected → Resubmit 次数 | 审批历史（尚未进入 CSV 导出） | 观察提报质量 |

> 当前原型已能提供日报 6/2/2/2/3/5 与 High 未闭环 1,5,7 的真实口径；Week20 新增 `GET /api/exports/tickets.csv` 后，日报与 High 清单所需字段都可从 OpsDesk 实时导出，其余 KPI 后续按需追加导出列或聚合接口。

## 6.1 导出字段 ↔ KPI / PAD 列映射（Week20 固定契约）

**接口**：`GET /api/exports/tickets.csv`（仅 Admin；`Authorization: Bearer <token>`）。

- 可选查询参数：`status`（`Open`/`InProgress`/`Closed`）、`priority`（`High`/`Medium`/`Low`）、`department`（文本部门，如 `Production` / `Facility`）；参数化查询防注入。
- 排序：按 `ticketNumber` 升序；输出：`text/csv; charset=utf-8`（带 UTF-8 BOM，兼容 Excel/PAD 中文）；`Content-Disposition: attachment; filename="opsdesk-tickets-<yyyyMMdd>.csv"`。
- 日期：ISO 8601 UTC（`yyyy-MM-ddTHH:mm:ssZ`）；未关闭的 `closedAt`/`closedBy` 输出空串。

| CSV 列（顺序固定） | 数据来源 | PAD 输入列 / 用途 | 支持的 KPI / 指标 |
| --- | --- | --- | --- |
| `ticketId` | `mnt_Ticket.mnt_TicketNumber` | 与 PAD 输入 CSV 的 `ticketId` 同名；对账主键 | High 未闭环清单编号（1,5,7）、清单与 API 对账 |
| `title` | `mnt_Title` | 日报/清单「标题」 | 明细展示、日报内容 |
| `device` | `mnt_Device` | 日报/清单「设备」 | 明细展示、设备故障频次（后续） |
| `status` | `mnt_Status`（`Open/InProgress/Closed`） | 高优先级流筛选 `status != Closed` | 未闭环累计、High 未闭环清单 |
| `priority` | `mnt_Priority`（`High/Medium/Low`） | 高优先级流筛选 `priority = High` | High 未闭环占比、High 清单 |
| `createdAt` | `mnt_CreatedAt`（UTC ISO 8601） | 日报按日期统计新建 | 当日新建工单数 |
| `closedAt` | `mnt_ClosedAt`（UTC ISO 8601） | 日报按日期统计关闭；归档 | 当日关闭数、当日关闭率、平均关闭时长 |
| `closedBy` | 最近一次 `Closed` 历史的 `ChangedBy.EmployeeNo`（未关闭为空；重开后取最新关闭人） | 归档/审计「关闭人」 | 按管理员统计关闭量（后续） |
| `department`（追加第 9 列） | `mnt_Ticket.mnt_Department`（创建时报修人部门） | 日报「部门」列 / 过滤 | 部门维度新建/关闭/未闭环分组 KPI |
| `approvalRequired`（追加第 10 列） | `mnt_Ticket.mnt_ApprovalRequired`（`true/false`） | 审批合规分析 | 需审批工单数、High 待审批清单（后续） |

**PAD 流 ↔ 导出列映射（Week21 已接入：PAD 读 OpsDesk 实时导出 `exports\opsdesk-tickets.csv`）**：

| PAD 流 | 读取的导出列 | 过滤/汇总口径 | 样例（2026-12-13 全新种子） |
| --- | --- | --- | --- |
| High 未闭环清单（`HighPriorityOpenTickets_Live`，Week21 CSV 版） | 全部 10 列（筛选按列名：`priority`、`status`；输出保留 10 列） | 筛选 `priority = High` 再筛 `status <> Closed`，按源顺序输出；归档导出源文件 | `1,5,7`（3 行 + 表头，归档 `archive\opsdesk-tickets-2026-12-13.csv`）；旧 `verify-pad-high-open.ps1` / `PadCsvConsistencyTests` 仍可对账输出 CSV 与 API |
| 日报（`TicketDailyReport`，第 1 个 CSV 读取改为 `exports\opsdesk-tickets.csv`） | `ticketId,status,priority,createdAt,closedAt,department`（多出的 2 列按列名筛选不受影响） | `createdAt` 日期=报告日 → 当日新建；`closedAt` 日期=报告日 → 当日关闭；`status != Closed` → 未闭环；`priority=High && status != Closed` → High 未闭环 | 当日新建 6（#2/#4/#5/#6/#7/#8）、状态分布 2/2/2、当日关闭 3、未闭环 5、High 未闭环 1,5,7 |
| 归档 | 导出源文件全部 10 列 | PAD 复制 `exports\opsdesk-tickets.csv` 到 `archive` 并重命名带日期 | `archive\opsdesk-tickets-2026-12-13.csv`（8 行 + 表头） |

> 端到端验收（Week21 已实现）：`run-local-demo.ps1` 负责构建/启动/对账/导出（默认导出后停 API）；PAD 两条流由人在 Power Automate Desktop 手动运行；`verify-pad-live.ps1` 自动校验导出 10 列/8 行、日报 6/2/2/2/3/5 + 6 行明细、高优先级 10 列/3 行（1,5,7）与归档存在，输出 `PAD_LIVE: PASS`。详见 [docs/opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)。PAD 是桌面 GUI 流，不放入 CI；旧 `samples\powerplatform\*.csv/xlsx` 与旧 Excel 流保留作样例与历史证据。导出仅 Admin，Employee/Engineer 返回 403 `forbidden`；无 token 返回 401 `unauthorized` + `WWW-Authenticate: Bearer`。

## 7. 非功能需求

| 维度 | 要求 | 当前落地 |
| --- | --- | --- |
| 身份与安全 | 真实登录、密码哈希、JWT 校验、401/403 ProblemDetails、登录限流、安全默认开关 | PBKDF2-HMACSHA256（10 万次迭代 + 随机盐 + 固定时间比较）；JWT HS256 校验 issuer/audience/签名/有效期；密钥仅 User Secrets/环境变量；`X-Demo-User` 已移除；`POST /api/auth/login` 按 IP 固定窗口默认 5 次/分钟（`Auth:LoginRateLimit:PermitLimit` 可配置；本地演示脚本设 100 以支持 8 账号切换；超限 429 `rate_limited`）；`Seed__DemoUsers` / `Seed__DemoProfile` / `OpenApi__Enabled` 在 Production 默认关闭 |
| 数据与迁移 | 空库可迁移建四表/索引/外键；迁移文件入库 | EF Core 迁移 `InitialCreate` + `AddUserPasswordHash`；启动 `Database.Migrate()`；`MigrationTests` 校验建库结果；Week22 起种子写入受 `Seed__DemoUsers` 控制（Production 默认不写入演示账号）；Week24 补充：8 个多角色/多部门演示账号 + `Seed__DemoProfile=rich` 追加 16 条跨部门工单（合计 24 条） |
| 并发与一致性 | 不静默覆盖；编号不重复；写失败无部分落库 | `mnt_Version` 乐观并发；编号唯一索引 + 清理跟踪重试；Week22 事务边界审计确认所有写操作单次 `SaveChangesAsync`（EF 隐式事务），补失败原子性测试，不拆显式事务 |
| 可复现 | 一条命令启动/迁移/健康检查/对账/导出/工作台；测试离线可跑 | `scripts/run-local-demo.ps1`（Week24 起 6 步：STEP 1/6 自动 `npm ci`+`npm run build` 前端，STEP 4/6 校验 `/demo.html` 与 `/app/` 200，STEP 6/6 实时导出；自动生成临时 JWT 密钥，显式本地演示开关；默认导出后停 API；`-SkipWebBuild` 回退 `/demo.html`；`-RichDemo` 切换 24 条丰富演示档并运行 `verify-rich-demo.ps1`）；`tests/OpsDesk.Tests` 108 个 + 全解决方案 224 个离线测试 |
| 产品体验 | 商业产品形态的 Web 界面、状态完整、移动端可用 | Week23 `apps/opsdesk-web`（React 19 + TypeScript + Vite 8 + Fluent UI 9）托管在 `/app/`（hash 路由，`/demo.html` 保底）：登录/角色范围/仪表盘/工单列表/详情/审批队列/导出报表；skeleton/空态/错态/toast/确认弹窗/禁用原因/键盘聚焦/390px；Week24 补充：登录页 8 个多角色/多部门演示账号一键填入（2 Admin / 3 Engineer / 3 Employee，Facility / Production / Logistics）；Playwright E2E 30 checks（base 档）+ v1.1 收尾 15 张 rich 前端截图与 4 分 29 秒 rich 演示视频 |
| 错误可解释 | ProblemDetails + 409 子错误码 | `approval_pending`/`approval_rejected`/`approval_missing`/`concurrency_conflict`/`ticket_number_conflict`/`invalid_credentials`/`rate_limited`/`unauthorized`/`forbidden` |
| 审计 | 关键动作留痕 | `mnt_TicketHistory` + `mnt_Approval` 全量记录 |
| 本地优先/无租户 | 不依赖 M365 租户；不伪造云端结果 | M365/Graph/Teams 仅附录/Stretch；真实 Dataverse/Power Platform 待租户 |
| 自动化分析 | PAD 读 OpsDesk 实时导出生成日报/清单/归档 | `export-opsdesk-tickets.ps1`（Admin JWT → `exports\opsdesk-tickets.csv`，10 列/8 行）→ PAD `TicketDailyReport`（6/2/2/2/3/5 + 6 行）与 `HighPriorityOpenTickets_Live`（3 行 1,5,7 + 归档）→ `verify-pad-live.ps1` PASS；旧 Excel v1 流保留 |
| 可观测性/运维 | 健康检查、日志、OpenAPI/Scalar 开关、容器化 | `/health` 匿名；`/openapi/v1.json` + `/scalar/v1` 仅在 Development 或 `OpenApi__Enabled=true` 映射；Week22 `Dockerfile.opsdesk` + `docker-compose.opsdesk.yml`（非 root、healthcheck、SQLite 数据卷、JWT 环境变量；CI `OpsDesk Docker Build/Smoke` 验证） |

## 8. 验收口径（当前迭代）

- 登录：`POST /api/auth/login` 使用 `EmployeeNo + 密码` 返回 `accessToken`/`tokenType=Bearer`/`expiresAt`/`user`；错误密码/未知用户 401 `invalid_credentials`；缺失参数 400 `validation`；同一 IP 默认每分钟第 6 次登录返回 429 ProblemDetails `rate_limited`（`Auth:LoginRateLimit:PermitLimit` 可配置，默认仍 5；本地演示脚本设 100 以支持 8 个演示账号快速切换）。
- 受保护资源：`/api/users`、`/api/tickets*` 不带/带错误/过期 token 返回 401 ProblemDetails + `WWW-Authenticate: Bearer`；仅带 `X-Demo-User` 返回 401；`/health`、`/demo.html` 匿名 200。
- 安全默认开关（Week22）：Development 默认写入演示种子并开放 OpenAPI/Scalar；Production 默认不写入演示账号（admin 登录 401）且 `/openapi/v1.json`、`/scalar/v1` 返回 404，仅显式 `Seed__DemoUsers=true` / `OpenApi__Enabled=true` 时开启（本地 compose / `run-local-demo.ps1` 显式开启，仅演示用）；`Seed__DemoProfile=rich` 仅在写入演示种子时生效。
- 角色与规则：**base 档** 8 条工单下 admin 8 / employee 4 / engineer 2（`engineer2` 3、`engineer3` 0、`employee2`/`employee3` 0）；**rich 档** 24 条工单下 admin/admin2 24、engineer 5、engineer2 7、engineer3 4、employee 10、employee2 5、employee3 5（详见 [dataverse-prototype.md](dataverse-prototype.md) §3）；原有 73 个行为断言全部保留并通过；Week19–24 补认证/导出/开关/限流/原子性/前端静态路由/丰富演示档多角色测试后 OpsDesk 测试 **108/108**，全解决方案 **224/224**（数字以仓库当前状态为准）。
- 新版 Web 前端（Week23）：`apps/opsdesk-web` 构建产物由 API 同源托管在 `/app/`（`/app` → `/app/` 重定向）；登录 JWT（`sessionStorage` + Bearer、401 过期回登录、退出清会话）；App Shell 显示当前用户与角色、按角色显示导航；Dashboard KPI（High 未闭环 3 / 待审批 3 / 可见 8 / 已关闭 3）、状态/优先级分布条形图、近期工单、待审批队列；工单列表状态/优先级/部门/关键字筛选、排序、分页、空态/错态、390px 卡片；详情基础信息/审批记录/历史时间线/版本/负责人，Admin 审批/驳回/关闭/重开/重新发起，409 子错误码中文可读，按钮禁用展示原因；审批队列带意见通过/驳回后自动刷新；导出与报表 Admin 导出 CSV、High+未闭环 `#1/#5/#7`、PAD 步骤；`scripts/run-web-e2e.ps1` Playwright 30 checks PASS，10 张截图。详见 [opsdesk-web.md](opsdesk-web.md)。
- 工作台（Week20 产品化）：`/demo.html` 登录框 → token 存 `sessionStorage` → 所有 API 请求带 `Authorization: Bearer`；顶部仪表概览（High+未闭环 3 / 需审批未闭环 3 / 可见工单 8 或 4 / 角色范围）；admin 可见 High+未闭环 `#1/#5/#7`，关闭 Pending 显示 `409 approval_pending`，审批后可关闭；employee 登录仅见自己 4 条、操作按钮禁用且说明原因；Admin 顶部可点击「导出 CSV」（`GET /api/exports/tickets.csv`）；401 过期自动清会话回登录页并提示；退出登录清空 sessionStorage。
- 导出接口（Week20）：`GET /api/exports/tickets.csv` 仅 Admin 200（`text/csv; charset=utf-8`，表头固定 10 列，UTF-8 BOM，`Content-Disposition` 文件名 `opsdesk-tickets-<yyyyMMdd>.csv`）；无 token 401；Employee/Engineer 403；支持 `status`/`priority`/`department` 过滤；种子全量 8 行、High+Open 为 `1,5,7`。
- OpenAPI/Scalar（Week20/22）：Development 默认或 `OpenApi__Enabled=true` 时 `GET /openapi/v1.json`（匿名 200，含 `OpsDesk API` 与 `Bearer` securityScheme/securityRequirement）与 `GET /scalar/v1`（匿名 200 HTML）可用；Production 默认 404；`/health` 匿名；`/api/*` 仍要求 Bearer。
- 一键演示（Week21/22，Week24 升级 6 步）：`scripts/run-local-demo.ps1` 显式设置本地演示开关（`Seed__DemoUsers=true`/`OpenApi__Enabled=true`，退出恢复），STEP 1/6 自动构建新版前端（缺 `node_modules` 时 `npm ci`）、STEP 2/6 构建 API、STEP 3/6 随机开发密钥启动与健康检查、STEP 4/6 检查 `/demo.html` 与 `/app/` 均 200、STEP 5/6 JWT 登录后 PAD 对账 PASS `1,5,7`、STEP 6/6 登录导出 `exports\opsdesk-tickets.csv`（`rows=8, cols=10, bom=true`），打印 `WEB_APP`/`WORKBENCH`，默认导出后停止并清理 API 进程；`-KeepRunning` 保留 API；`-SkipWebBuild` 跳过前端构建。
- 作品化收口（Week24）与 v1.1 收尾：修复干净克隆直接运行 `run-local-demo.ps1` 时 `/app/` 不可见的问题（脚本自动构建前端并在 STEP 4/6 断言 200，`-SkipWebBuild` 回退 `/demo.html`）；新增 [architecture.md](architecture.md)（架构图/数据流/状态机/安全/一致性/部署/测试策略/边界）、ADR [0002](adr/0002-auth-jwt-demo-seed.md)/[0003](adr/0003-pad-export-contract.md)/[0004](adr/0004-local-first-docker-security.md)、[opsdesk-demo-script.md](opsdesk-demo-script.md) 与演示视频 `docs/demo/opsdesk-demo.mp4`（v1.1 rich 版，约 4 分 29 秒，中文旁白+字幕，封面 `docs/images/opsdesk-demo-cover.png`）、[interview-guide.md](interview-guide.md)（30 秒/2 分钟/5 分钟讲法、20 问、边界声明、Tenant Sprint、简历 bullet 与作品集摘要）。
- 丰富演示档（Week24 补充，多角色/多部门）与 v1.1 收尾：演示账号扩至 8 个（`admin`/`admin2`、`engineer`/`engineer2`/`engineer3`、`employee`/`employee2`/`employee3`，覆盖 Facility / Production / Logistics）；`run-local-demo.ps1 -RichDemo`（或 `Seed__DemoProfile=rich`）在 base 8 条之上追加 `#9–#24`，合计 24 条：Open 10 / InProgress 6 / Closed 8；High 12 / Medium 7 / Low 5；Facility 9 / Production 10 / Logistics 5；审批 Pending 6 / Approved 4 / Rejected 1；`scripts/verify-rich-demo.ps1` 按 8 个账号逐一验证角色范围并输出 `MULTI_ROLE: PASS`；登录页 8 账号一键填入；PAD 输入/输出/样例与 E2E 仍以 base 8 条基线为准，视频/15 张前端截图已更新为 rich 档。
- 运维加固（Week22）：Production 默认关闭种子与 OpenAPI/Scalar（实测 `PROD_HEALTH=Healthy`、`PROD_LOGIN_HTTP=401`、`PROD_OPENAPI_HTTP=404`、`PROD_SCALAR_HTTP=404`）；登录限流 429 `rate_limited`；事务边界审计为单次 `SaveChangesAsync` + 失败原子性测试；容器 compose 非 root / healthcheck / 数据卷 `opsdesk-data` / `JWT_SIGNING_KEY` 必填，由 CI `OpsDesk Docker Build/Smoke` job 验证构建、healthy、登录导出、重启持久化（本机无 Docker，未本地实跑）。详见 [opsdesk-ops.md](opsdesk-ops.md)。
- PAD 实时闭环（Week21）：在 Power Automate Desktop 手动运行 `TicketDailyReport` 与 `HighPriorityOpenTickets_Live`（均读 `exports\opsdesk-tickets.csv`），产出 `daily-report-2026-12-13.md`（6/2/2/2/3/5 + 6 行明细 #2/#4/#5/#6/#7/#8）、`high-priority-open-2026-12-13.csv`（10 列/3 行 1,5,7）与 `archive\opsdesk-tickets-2026-12-13.csv`；`scripts/verify-pad-live.ps1` 输出 `PAD_LIVE: PASS`；PAD 桌面 GUI 不进 CI。

## 9. 风险与未决问题

| 问题 | 当前处理 | 后续计划 |
| --- | --- | --- |
| 目录名与品牌 OpsDesk 不一致 | Week20 已统一改名为 `src/OpsDesk.Api` + `tests/OpsDesk.Tests`，数据库 `opsdesk.db` | 已完成（Week20） |
| 显式事务/回滚测试 | Week22 审计：所有写操作单次 `SaveChangesAsync`（EF 隐式事务，原子）；补 `FailedWrite_ClosePendingHigh_IsAtomic...` 测试；不拆显式事务 | 若未来出现跨多次 SaveChanges 的流程再显式包事务并补回滚测试 |
| 登录限流/失败锁定/刷新令牌 | Week22 已补按 IP 登录限流（默认 5 次/分钟、可用 `Auth:LoginRateLimit:PermitLimit` 配置，本地演示脚本设 100，429 `rate_limited`，内存单实例）；仍无失败锁定/刷新令牌/服务端吊销 | 多实例/公网部署需分布式限流 + 可信代理头；刷新令牌按需评估 |
| 工作台登录态在 `sessionStorage` | 本地演示可接受；页面与前端文档已说明 | 生产需考虑 HttpOnly Cookie/CSRF/XSS |
| 新版前端产物与 E2E 边界 | 构建产物 `wwwroot/app` gitignore，运行 API 前需构建（`run-web-e2e.ps1` 自动构建；旧 `/demo.html` 保底）；JS 单包约 605 kB 未拆包；Playwright 依赖本机 Edge，未进 CI | 需要时按路由动态 import 拆包；浏览器 E2E 可选接入具备浏览器的 CI runner；token 仍为 `sessionStorage`，生产评估 Cookie/SSO |
| 部门/权限为文本近似 | `mnt_Department` + 服务层范围 | 云端可映射 Business Unit/安全角色 |
| 附件/归档/通知 | 原型未包含附件；通知/归档待租户或本地化 | Week20 已提供 CSV 导出用于外部归档；附件/通知仍待租户或 Week22+ 评估；M365 作为 Stretch |
| 旧库 `PasswordHash` 为空无法登录 | 迁移新增列默认空 | 本地删旧库重建或重跑种子；文档说明 |
| PAD 实时导出已接通，但 PAD 为桌面 GUI 流 | Week21 `TicketDailyReport` / `HighPriorityOpenTickets_Live` 读 `exports\opsdesk-tickets.csv`；`verify-pad-live.ps1` 自动验收；日期/输出名仍硬编码 2026-12-13 | 不放入 CI、不由脚本自动触发；每天运行需将日期/文件名改为变量；数据可复现依赖全新 DB 种子 |
| KPI 自动化仅日报与 High 清单 | 实时导出已支持 createdAt/closedAt/status/priority/department；审批等待/重审次数列尚未导出 | Week22+ 按需扩展导出列或聚合接口 |
| 导出仅 Admin | 本周按要求限制 Admin；Engineer 本部门导出未开 | 视 PAD 需求评估 Engineer 本部门范围导出 |
| 生产账号引导未实现 | Week22 Production 默认不写演示种子（避免 `admin/Admin#123` 上线）；开启种子仅本地 compose/脚本并注明仅演示 | 尚无正式 Bootstrap 管理员/CLI；生产需受控初始化方式 |
| Docker 容器未本机实跑 | 本机无 Docker CLI；`Dockerfile.opsdesk` + `docker-compose.opsdesk.yml` 已就绪，CI `OpsDesk Docker Build/Smoke` 验证非 root/healthy/登录导出/OpenAPI/重启持久化 | 在具备 Docker 的机器可按 [opsdesk-ops.md](opsdesk-ops.md) 复跑 |
| OpenAPI/Scalar 生产默认关闭 | Week22 `OpenApi__Enabled` 开关已落地（Production 默认 404，显式 true 才映射）；仍为本地/演示用途、无鉴权/OAuth 登录流 | 生产不开启；如需开放需加鉴权与网络边界 |
| PL-900 自测与演示视频 | 后置 | 最终阶段视岗位需要处理 |

## 10. 后续迭代建议（Week24+）

1. 生产化（如继续）：Bootstrap 管理员 CLI、分布式限流与可信代理头、JWT 刷新/吊销或 Entra、HttpOnly Cookie/CSRF、SQL Server/Azure SQL、OpenTelemetry 指标/日志。
2. 前端可选优化：按路由代码分割降低首包（当前 JS 约 605 kB / gzip 168 kB）、按需补充浏览器 E2E 到带浏览器的 CI runner、评估 Cookie/SSO 方案。
3. 可选扩展：导出脚本参数化（status/priority/department）、审批等待时长等列；拿到租户后按 [interview-guide.md](interview-guide.md) §7 Tenant Sprint 推进 Dataverse/Teams/Graph。
4. PL-900 模块 3–4 与自测按目标岗位需要安排。

### Week24 补充变更记录（多角色丰富演示档）

- 种子与角色：`PrototypeSeeder` 扩至 8 个多角色/多部门演示账号（2 Admin / 3 Engineer / 3 Employee）；新增 `SeedRichDemo`（env `Seed__DemoProfile=rich`）在 base `#1–#8` 上追加 `#9–#24` 共 16 条跨部门工单（合计 24 条：状态 10/6/8、优先级 12/7/5、部门 9/10/5；审批 Pending 6 / Approved 4 / Rejected 1，`#20` 可用于演示重新发起审批）；base 8 条基线保持不变，PAD 对账/E2E/演示视频/截图不受影响。
- 入口与体验：`run-local-demo.ps1 -RichDemo`（STEP 5 调 `scripts/verify-rich-demo.ps1` 输出 `MULTI_ROLE: PASS`，STEP 6 导出 24 行）；`start-opsdesk.ps1 -RichDemo`；`/app/` 登录页 8 个多角色/多部门按钮（两列布局，1280×720 与 390px 无溢出）；登录限流 `Auth:LoginRateLimit:PermitLimit` 可配置，本地演示脚本显式设 100 以避免快速切换账号被 429 拦截（生产默认仍 5 次/分钟）。
- 测试与文档：`tests/OpsDesk.Tests` **108/108**（新增 `RichDemoSeedTests` 3 与可配置限流测试 1）、全解决方案 **224/224**；README（8 账号表、丰富演示档说明）、`dataverse-prototype.md` v2.9、`architecture.md`、`interview-guide.md`、`opsdesk-web.md`、`opsdesk-ops.md`、`m365-setup.md` 追踪表 125–128 同步；视频/截图按要求暂不重录并在文档注明基线差异。

### Week24 变更记录（2026-12-16，作品化收口）

- 修复干净克隆 `/app/` 体验：`scripts/run-local-demo.ps1` 升级为 6 步——STEP 1/6 自动 `npm ci`（缺依赖时）+ `npm run build`，STEP 4/6 同时校验 `/demo.html` 与 `/app/` 200（`APP: .../app/ -> HTTP 200 (root div)`），新增 `-SkipWebBuild` 回退 `/demo.html`；README/`dataverse-prototype.md` §8/`opsdesk-web.md`/`opsdesk-ops.md` 同步。
- 作品包装：新增 [architecture.md](architecture.md)（Context/组件/ER/登录与审批关闭重开/导出 PAD 时序/状态机/安全/一致性/部署/可观测性/测试策略/边界，含 Mermaid 图）；新增 ADR [0002 JWT/种子](adr/0002-auth-jwt-demo-seed.md)、[0003 PAD 导出契约](adr/0003-pad-export-contract.md)、[0004 本地优先/Docker/安全默认](adr/0004-local-first-docker-security.md)；新增 [opsdesk-demo-script.md](opsdesk-demo-script.md) 与演示视频 `docs/demo/opsdesk-demo.mp4`（约 4 分 36 秒）；新增 [interview-guide.md](interview-guide.md)（含简历 bullet 与作品集摘要）。
- 验收/测试：`tests/OpsDesk.Tests` 104/104、全解决方案 220/220 保持；`verify-pad-live.ps1` → `PAD_LIVE: PASS`；`run-local-demo.ps1` 6 步回归 PASS（删除本机 `wwwroot/app` 后重建并校验 `/app/` 200）；CI 5 job 保持。

### Week23 变更记录（2026-12-16）

- 新版 Web 前端：新增 `apps/opsdesk-web`（React 19 + TypeScript + Vite 8.4.2 + Fluent UI 9，不引入 Ant Design/MUI；图表用纯 CSS/SVG 条形图）；`base=/app/`，开发时 Vite 5174 代理 `/api`、`/health` 到 `http://127.0.0.1:18090`；`npm run build` 输出到 `src/OpsDesk.Api/wwwroot/app` 并由 API 同源托管在 `/app/`，`/demo.html` 保留为保底。
- 页面与产品状态：登录、App Shell（左侧导航/顶部当前用户与角色/退出/响应式）、Dashboard（KPI 4 卡、状态与优先级分布、近期工单、待审批队列）、工单列表（筛选/排序/分页/移动卡片/空态错态/skeleton）、工单详情（基础信息、审批记录、历史时间线、版本、负责人、Admin 审批/驳回/关闭/重开/重新发起、409 中文可读、确认弹窗、禁用原因）、审批队列（Admin，带意见通过/驳回后自动刷新）、导出与报表（Admin CSV 导出、High+未闭环、PAD 演示步骤）；390px 移动端可用、键盘聚焦、toast。
- 后端/构建集成：`Program.cs` 精确路径 `/app` → `/app/`（新增 `ApiTests` 1 个，OpsDesk **104/104**、全解决方案 **220/220**）；`Dockerfile.opsdesk` 新增 `node:24-alpine` 前端构建阶段；`.gitignore` 忽略 `src/OpsDesk.Api/wwwroot/app/`，`.dockerignore` 排除 `node_modules`/`tsbuildinfo`/`wwwroot/app`；CI 新增 `opsdesk-web` job（`npm ci` + `npm run build` + artifact）并在 `opsdesk-docker` 冒烟 `/app/`。
- E2E 与证据：`scripts/run-web-e2e.ps1`（一键构建前端/API、临时种子库、Production + 显式演示开关、Playwright + 本机 Edge）`WEB_E2E: PASS (30 checks)`；10 张截图 `docs/images/opsdesk-web-*.png`；`run-local-demo.ps1` 与 `verify-pad-live.ps1` 仍 PASS；新增 [docs/opsdesk-web.md](opsdesk-web.md)。
- 明确不做：深色模式、国际化/多语言、拖拽看板、复杂动画、假数据图表、通知中心、移动 App、SSO/Entra、在线聊天或 Copilot。

### Week22 变更记录（2026-12-16）

- 安全默认值：`Seed__DemoUsers`（Development 默认 true，Production 默认 false）与 `OpenApi__Enabled`（Development 默认 true，Production 默认 false）；Production 默认不写演示账号、`/openapi/v1.json` 与 `/scalar/v1` 404；本地 compose / `run-local-demo.ps1` 显式开启并注明仅本地演示。
- 登录限流：`POST /api/auth/login` 按 IP 固定窗口 5 次/分钟，超限 429 ProblemDetails `rate_limited`（仅登录端点；内存单实例）。
- 事务边界：审计全部写操作均为单次 `SaveChangesAsync`（EF 隐式事务），不拆显式事务；补失败原子性测试（关闭 Pending High 409 后版本/状态/历史/审批不变）。
- 容器化：`Dockerfile.opsdesk` + `docker-compose.opsdesk.yml`（非 root、healthcheck、SQLite 数据卷 `opsdesk-data`、`JWT_SIGNING_KEY` 必填、本地 compose 显式开演示开关）；新增 CI `OpsDesk Docker Build / Smoke` job（含重启后数据持久化校验）。
- 测试：OpsDesk 95 → **103**（`OpsHardeningTests` 8 个：种子/OpenAPI 开关 6、限流 1、原子性 1）；全解决方案 **219**；`run-local-demo.ps1` 与 `verify-pad-live.ps1` 仍 PASS；新增 `docs/opsdesk-ops.md`。

### Week21 变更记录（2026-12-16）

- 新增 `scripts/export-opsdesk-tickets.ps1`（admin JWT → `/api/exports/tickets.csv` → `exports\opsdesk-tickets.csv`，校验 10 列/8 行，不落密钥）与 `scripts/verify-pad-live.ps1`（导出/日报/高优先级/归档校验，`PAD_LIVE: PASS`）。
- `run-local-demo.ps1` 升级为 5 步（新增 STEP 5 实时导出；默认导出后停 API，`-KeepRunning` 保留）；PAD 两条流在控制台手动运行，不伪造自动触发。
- PAD `TicketDailyReport` 第 1 个 CSV 读取改读 `exports\opsdesk-tickets.csv`（输出 6/2/2/2/3/5 + 6 行）；新建 `HighPriorityOpenTickets_Live` 读同一导出，输出 10 列/3 行（1,5,7）并归档 `archive\opsdesk-tickets-2026-12-13.csv`；旧 Excel 流保留为 v1 证据。
- `.gitignore` 忽略 `exports/`；新增 `docs/opsdesk-pad-e2e.md`；截图 `opsdesk-pad-daily-live.png`、`opsdesk-pad-high-live.png`；测试保持 95/95 与 211/211，CI 绿。

### Week20 变更记录（2026-12-16）

- 统一改名：`src/DataversePrototype` → `src/OpsDesk.Api`，`tests/DataversePrototype.Tests` → `tests/OpsDesk.Tests`，数据库 `opsdesk.db`（rename-only commit；旧 `Maintenance.Api` 不动）。
- 工作台产品化：仪表概览（High+未闭环/需审批/可见工单/角色范围）、角色说明、Admin 导出 CSV 按钮、401 过期提示与退出登录；新截图 `opsdesk-admin-dashboard.png`、`opsdesk-approval-409.png`、`opsdesk-employee-view.png`。
- OpenAPI/Scalar：新增 `Microsoft.AspNetCore.OpenApi` + `Scalar.AspNetCore`，声明 JWT Bearer 安全方案。
- CSV 导出：新增 `GET /api/exports/tickets.csv`（Admin + 过滤 + 10 列固定契约 + UTF-8 BOM + `Content-Disposition`），补齐 401/403/表头/行数/排序/过滤/转义/PAD 157 兼容测试。
- 测试：OpsDesk 86 → **95**（ExportTests 8 + 工作台产品化契约 1）；全解决方案 **211**；`run-local-demo.ps1` 改名后仍 PASS；CI 绿。
