# OpsDesk 业务分析（初稿 v0）

- 日期：2026-12-16
- 范围：设备维保工单闭环平台 OpsDesk（由本地 Dataverse 原型升级；`src/OpsDesk.Api` 暂用路径）
- 状态：初稿（Week19）；后续在 Week20–23 随工作台/导出/工程化继续补齐
- 关联：[FINAL_PROJECT_BRIEF.md](../FINAL_PROJECT_BRIEF.md)、[ADR-0001](adr/0001-core-backend.md)、[docs/dataverse-prototype.md](dataverse-prototype.md)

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
  → PAD 读取导出/CSV 生成日报（当日新建/关闭/未闭环）与高优先级未闭环清单（当前 #1/#5/#7）
  → 本地归档（后续：导出/附件/通知）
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
| 平均关闭时长 | `ClosedAt - CreatedAt` 的均值（按优先级/部门分组） | 后续导出/报表 | 评估处理 SLA 与资源瓶颈 |
| 审批等待时长 | `Approved/Rejected` 的 `DecidedAt - CreatedAt` | `mnt_Approval` 聚合 | 衡量审批是否成为瓶颈 |
| High 未闭环占比 | High 未闭环 ÷ 全部未闭环 | 日报/API | 风险结构指标 |
| 驳回后重审次数 | 同一工单 Rejected → Resubmit 次数 | 审批历史 | 观察提报质量 |

> 当前原型已能提供日报 6/2/2/2/3/5 与 High 未闭环 1,5,7 的真实口径；其余 KPI 为后续导出接口/报表的扩展方向。

## 7. 非功能需求

| 维度 | 要求 | 当前落地 |
| --- | --- | --- |
| 身份与安全 | 真实登录、密码哈希、JWT 校验、401/403 ProblemDetails | PBKDF2-HMACSHA256（10 万次迭代 + 随机盐 + 固定时间比较）；JWT HS256 校验 issuer/audience/签名/有效期；密钥仅 User Secrets/环境变量；`X-Demo-User` 已移除 |
| 数据与迁移 | 空库可迁移建四表/索引/外键；迁移文件入库 | EF Core 迁移 `InitialCreate` + `AddUserPasswordHash`；启动 `Database.Migrate()`；`MigrationTests` 校验建库结果 |
| 并发与一致性 | 不静默覆盖；编号不重复 | `mnt_Version` 乐观并发；编号唯一索引 + 清理跟踪重试；服务内多步写为单次 `SaveChanges` 语义（显式事务列入 Should-have） |
| 可复现 | 一条命令启动/迁移/健康检查/对账/工作台；测试离线可跑 | `scripts/run-local-demo.ps1`（自动生成临时 JWT 密钥）；全解决方案 189+ 离线测试 |
| 错误可解释 | ProblemDetails + 409 子错误码 | `approval_pending`/`approval_rejected`/`approval_missing`/`concurrency_conflict`/`ticket_number_conflict`/`invalid_credentials`/`unauthorized`/`forbidden` |
| 审计 | 关键动作留痕 | `mnt_TicketHistory` + `mnt_Approval` 全量记录 |
| 本地优先/无租户 | 不依赖 M365 租户；不伪造云端结果 | M365/Graph/Teams 仅附录/Stretch；真实 Dataverse/Power Platform 待租户 |
| 自动化分析 | PAD 可读取导出文件生成日报/清单 | PAD 原生/脚本/Excel 三条流 + `verify-pad-high-open.ps1` + `PadCsvConsistencyTests` |
| 可观测性/运维 | 健康检查、日志、后续 Docker/OpenAPI | `/health` 匿名；Docker/OpenAPI 列入 Week20–22 |

## 8. 验收口径（当前迭代）

- 登录：`POST /api/auth/login` 使用 `EmployeeNo + 密码` 返回 `accessToken`/`tokenType=Bearer`/`expiresAt`/`user`；错误密码/未知用户 401 `invalid_credentials`；缺失参数 400 `validation`。
- 受保护资源：`/api/users`、`/api/tickets*` 不带/带错误/过期 token 返回 401 ProblemDetails + `WWW-Authenticate: Bearer`；仅带 `X-Demo-User` 返回 401；`/health`、`/demo.html` 匿名 200。
- 角色与规则：admin 8 / employee 4 / engineer 2 可见范围；原有 73 个行为断言全部保留并通过；新增登录/401/403/角色/工作台测试后原型测试 **86/86**，全解决方案 **202/202**（数字以仓库当前状态为准）。
- 工作台：`/demo.html` 登录框 → token 存 `sessionStorage` → 所有 API 请求带 `Authorization: Bearer`；admin 登录可见 High+未闭环 `#1/#5/#7`，关闭 Pending 显示 `409 approval_pending`，审批后可关闭；employee 登录仅见自己 4 条且操作按钮禁用；退出登录清空 sessionStorage。
- 一键演示：`scripts/run-local-demo.ps1` 自动以随机开发密钥启动、健康检查、`/demo.html` 200、JWT 登录后 PAD 对账 PASS `1,5,7`，默认退出清理进程。

## 9. 风险与未决问题

| 问题 | 当前处理 | 后续计划 |
| --- | --- | --- |
| 目录名与品牌 OpsDesk 不一致 | Week20 已统一改名为 `src/OpsDesk.Api` + `tests/OpsDesk.Tests`，数据库 `opsdesk.db` | 已完成（Week20） |
| 显式事务/回滚测试未做 | 多步写依赖单次 `SaveChanges`；文档已注明 | Should-have：显式事务 + 回滚测试 |
| 登录限流/失败锁定/刷新令牌未做 | 仅 JWT 有效期（60 分钟）+ sessionStorage | Week20+ 视需要补限流/刷新 |
| 工作台登录态在 `sessionStorage` | 本地演示可接受；页面已说明 | 生产需考虑 HttpOnly Cookie/CSRF/XSS |
| 部门/权限为文本近似 | `mnt_Department` + 服务层范围 | 云端可映射 Business Unit/安全角色 |
| 附件/归档/通知 | 原型未包含附件；通知/归档待租户或本地化 | Week20–22 评估本地附件/导出，M365 作为 Stretch |
| 旧库 `PasswordHash` 为空无法登录 | 迁移新增列默认空 | 本地删旧库重建或重跑种子；文档说明 |
| KPI 仅日报与 High 清单已落地 | 其余 KPI 未自动化 | Week21 导出接口 + PAD/报表扩展 |
| PL-900 自测与演示视频 | 后置 | 最终阶段视岗位需要处理 |

## 10. 下一迭代建议（Week20）

1. 工作台产品化：登录态保持、角色视图、操作反馈、错误码/版本展示、视觉统一；评估把 `DataversePrototype` 更名为 `OpsDesk.Api`。
2. OpenAPI/Scalar 与导出接口（供 PAD 读取）：先定义 CSV/JSON 导出契约。
3. 工程化：Docker Compose、重置演示数据脚本；把业务分析中的 KPI 口径与接口输出对齐。
