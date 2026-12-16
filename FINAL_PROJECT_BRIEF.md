# 最终实战项目 Brief（求职作品版）

- 日期：2026-12-16
- 方向确认（2026-12-16）：**C. 全栈业务应用 / 技术顾问**。
- 核心修订（2026-12-16 二次确认）：检查两套代码后，**最终核心改为 `DataversePrototype` 升级为 OpsDesk**（业务内核完整：审批/范围/迁移/并发/工作台/PAD/73 测试）；`Maintenance.Api` 保留为 **v0 历史版本**与 JWT/认证代码参考；Teams/Graph 为 M365 附录/Stretch。
- 定位：**不是毕设，是求职作品**——用一个完整、能跑、能讲清取舍的业务系统，证明你可以独立理解业务、做技术决策、交付并解释结果。
- 当前进度：Week1–18 已完成；阶段三收口 tag `v0.3-stage3-local`；PL-900 自测与演示视频仍后置。

---

## 1. 先回答：接下来就是最终项目吗？

**是。** 从能力建设角度，你已经完成了：

- .NET 后端：Minimal API、EF Core 迁移、JWT/RBAC、附件、测试、Docker、OpenAPI/Scalar；
- Microsoft 365：Teams Tab/Bot、Graph mock、SharePoint 归档设计、Playground 联调；
- Power Platform：Dataverse 四表模型、PAD 原生/Excel/脚本流、审批/并发/工作台原型、PAD↔API 对账；
- 工程习惯：Git/PR/CI、验收报告、证据截图、边界诚实声明。

继续加“横向小功能”的收益已经递减。接下来的核心问题不是“还会什么”，而是：

> 能不能把已有能力收束成**一个业务闭环、一个可演示、可解释、可复现的系统**，并说清楚为什么这样设计？

所以建议：**Week18 只花约 0.5–1 天做阶段三收口（报告/README/tag），其余时间直接进入最终实战项目。** 不再用一整周做验收仪式，也不把 PL-900/视频当阻塞项。

---

## 2. 求职作品的完成标准（Definition of Done）

不是“功能多”，而是下面 8 条都能做到：

1. **业务闭环**：一个真实场景从头到尾跑通（报修 → 处理 → 审批 → 关闭 → 日报/归档），不是多个孤立 demo。
2. **一条命令可运行**：新机器/新目录按 README 能起服务、跑迁移、进工作台、跑演示。
3. **真实工程边界**：有认证/授权、数据迁移、错误处理、并发或幂等、测试、CI；不靠演示头/假数据撑门面。
4. **可讲清取舍**：为什么这样拆服务？为什么 PAD 而不是全部代码？为什么本地优先/云端待租户？哪些是必须，哪些是刻意不做？
5. **测试与证据**：核心规则有自动化测试；有 CI、关键截图、演示视频/步骤；数字对得上仓库当前状态。
6. **文档像交付物**：README 先讲业务，再讲架构/运行/边界；有架构图、数据流、ADR（关键决策记录）。
7. **面试可讲**：能用 3 分钟讲清问题、约束、方案、结果、教训；能扛住“为什么不用 X/如果数据量增大怎么办/如果租户没了怎么办”的追问。
8. **边界诚实**：没租户就写本地+Mock/待租户；不伪造云端证据；不把“设计过”说成“上线过”。

> 求职时，面试官更看重“你是否能独立把一个业务问题定位、拆解、取舍、交付、复盘”，而不是你列了多少技术名词。

---

## 3. 当前最大的架构问题：两个工单后端

现在仓库里有两个都能处理工单的系统：

| | `Maintenance.Api` | `DataversePrototype` |
|---|---|---|
| 强项 | JWT/RBAC、附件、OpenAPI/Scalar、Docker、70 测试、Teams Tab/Bot 已接 | 审批↔关闭、并发版本号、迁移、历史/审批、工作台、PAD 对账、73 测试 |
| 缺项 | 没有审批/High 规则（需补） | `X-Demo-User` 演示认证、无附件/OpenAPI、与 Teams 未接 |
| 适合 | **v0 历史版本 / M365 预研参考**（领域薄，但认证/运维成熟） | **最终核心（OpsDesk）来源**：业务闭环与工作台/测试已完整 |

**最终项目必须先做一个决定：唯一 System of Record 是哪一个。** 不要试图把两个后端长期并行接进同一个流程，否则数据/认证/权限会有两套真相，面试时也讲不圆。

### 最终确认（C）：`DataversePrototype` 升级为 OpsDesk 核心；`Maintenance.Api` 为 v0 / M365 参考

**2026-12-16 更新：在给 Week19 做计划时检查了 `Maintenance.Api` 实际代码，发现它的工单领域很薄**——`Ticket` 只有 `Id/Title/Device/Status/CreatedAt`，服务只有 Create/Update/Close，没有优先级、报修人/负责人、部门、审批、版本并发、重开、状态流转。若以它为核心，需要把 DataversePrototype 的整套领域模型迁移进去，等于重写业务核心，还要改现有 Teams/Bot 契约和 70 个测试；风险高、收益低。

因此最终选择：

- **最终核心**：`DataversePrototype`（已具备审批↔关闭、重开重审批、部门范围、字段权限、Version 并发、409 子错误码、迁移、工作台、PAD 对账、73 测试），升级/品牌化为 **OpsDesk**；
- **补齐缺口**：从 `Maintenance.Api` 复用 JWT/密码哈希/登录/角色策略（`JwtOptions`、`JwtTokenService`、`Pbkdf2PasswordHasher`、`AuthService`、`Policies`、`Roles`），加真实登录并替换 `X-Demo-User`；补 OpenAPI/Docker/交付文档；
- **`Maintenance.Api` / Teams / Graph**：保留为 v0 历史版本与 M365 预研附录，不参与最终主流程；不做 Teams 真实集成（无租户）；
- 为什么不是“两头都做”：C 方向不需要 Teams 集成；核心业务价值在 OpsDesk；维护两套后端只会让演示/面试叙事变乱。

**旧建议（已废弃）**：之前推荐 Maintenance.Api 为核心、把审批迁入；该建议基于“Teams 已接 + JWT 成熟”，但忽略了 Maintenance.Api 工单领域过薄、而 M365 已被你明确排除。以本节的最终决策为准。

---

## 4. 推荐范围：设备维保闭环平台

业务故事：设备科每天处理 30–50 张维修工单，靠电话/邮件漏单、无审计、无统计。系统要做到：

```text
员工/工程师通过本地工作台报修
  → 分配工程师
  → 处理中（高优先级需审批：Pending → Approved/Rejected）
  → 关闭（High 审批未通过不能关闭；关闭后锁定关键字段）
  → 当日/当周日报、高优先级未闭环清单（PAD）
  → 本地归档 + 本地通知/导出（M365/Graph 仅在附录/Stretch 中）
```

### Must-have（不做完不算闭环）

1. **唯一核心 API**：`OpsDesk`（由 `DataversePrototype` 升级）为 System of Record，保留审批↔关闭、重开重审批、部门范围、字段权限、版本并发、409 子错误码、迁移、工作台与 PAD 对账；**补真实 JWT/RBAC 登录**（复用 `Maintenance.Api` 的认证代码）与 OpenAPI/Scalar。
2. **本地管理台**：在现有 `/demo.html` 基础上升级为 **OpsDesk 工作台**（JWT 登录 + 角色视图），能看工单/历史/审批，能审批/关闭/重开，能显示错误码；不依赖 Teams。
3. **PAD 自动化接入**：OpsDesk 导出接口 → PAD 读 Excel/CSV → 日报 + 高优先级清单 + 归档；一键脚本可复现。
4. **业务分析与交付文档（C 方向核心差异）**：
   - `docs/business-analysis.md`：AS-IS/TO-BE 流程、角色与职责、痛点、规则（审批/关闭）、KPI（如关闭时长、超时未闭环）、非功能需求与验收口径；
   - `docs/architecture.md` + ADR（4 条以上：OpsDesk 核心选择、Maintenance.Api 降为 v0、JWT、PAD、本地优先/云待租户、为何不依赖 Teams）；
   - `README.md` 先讲业务再讲技术；`docs/demo-runbook.md` 5 步演示与常见问题；
   - 面试可讲的“需求→取舍→交付→复盘”故事。
5. **工程交付**：Docker Compose（或等价一键运行）、健康检查、种子/重置、CI、测试（保留并补充核心规则/集成测试）、迁移与配置说明。
6. **证据包**：一条命令启动 + 5 步演示 + 3–5 分钟视频（最终阶段录）+ 截图 + 测试/CI 数字 + 边界声明。

### Should-have（时间允许）

- 明确事务/回滚测试（继承 DataversePrototype 的并发与多步写经验）；
- 本地附件存储/归档（Maintenance.Api 已有附件 provider）；
- 操作审计/结构化日志/请求追踪；
- 一键重置演示数据、脚本化烟雾测试；
- 本地 Outbox/通知记录（不依赖 M365；供以后接 Teams/邮件）。

### Stretch（可选，不作为完成条件）

- 有租户时：Entra ID/Teams/Graph/SharePoint 真实联调（把已有 mock/原型接上）；
- Power Platform 方向：把审批/工作台做成 Power Apps/Dataverse 设计包 + ALM 文档；
- 部署到低成本 VPS/Azure（有预算时）；
- 性能压测、OpenTelemetry。

### 明确不做

- 不再补 PL-900 题、不刷低含金量功能；
- 不做 Copilot/多租户 SaaS/复杂权限模型；
- **不把 Teams/Graph 真实集成当作完成条件**（无租户/开发者订阅，不伪造）；
- 不买 Power Platform Premium；不伪造云端截图；
- 不为了“技术栈多”把两个后端继续并行。

---

## 5. 建议节奏（Week18–Week24）

| 周 | 目标 | 产出 |
|---|---|---|
| **Week18（≤1 天）** | 阶段三收口：`ACCEPTANCE_STAGE3.md`、README、tag；方向 C 已确认；核心修订为 OpsDesk（DataversePrototype 升级） | 验收包 + 本 Brief 确认版 |
| Week19 | 最终项目开工：ADR（核心切换）；复用 Maintenance.Api 的 JWT/密码哈希/登录/角色策略到 OpsDesk；替换 `X-Demo-User`；工作台最小 JWT 登录；业务分析初稿；73 行为测试保持通过 | 真实登录的核心 API + ADR + 测试 |
| Week20 | 工作台产品化：角色视图、审批/关闭/重开、错误码展示；产品名 OpsDesk 统一（可改项目名）；OpenAPI/Scalar | 可演示 UI + API 文档 |
| Week21 | 自动化闭环：OpsDesk 导出 → PAD 日报/高优先级/归档；一键演示脚本与对账 | 端到端流程 |
| Week22 | 工程化：Docker Compose、种子/重置、健康检查、CI、端到端测试 | 可复现交付 |
| Week23 | 作品打磨：业务分析/架构/ADR/演示脚本、性能与安全复核；录 3–5 分钟演示视频 | 作品包 + 视频 |
| Week24 | 缓冲与收尾：修复、面试叙事、最终 tag；PL-900 视岗位需要处理 | 最终提交 |

> 如果 Week18 收口只用 2–3 小时，可以直接开始 Week19 的第一项，不必等下一周。

---

## 6. 作品包清单（面试时拿得出手）

- `README.md`：业务场景/角色/流程 → 架构图 → 如何运行 → 演示路径 → 测试/CI → 设计取舍 → 边界；
- `docs/business-analysis.md`：AS-IS/TO-BE、角色矩阵、业务规则、KPI、验收口径（C 方向的硬通货）；
- `docs/architecture.md` + `docs/adr/`（至少 4 条决策：为何选择 OpsDesk/DataversePrototype 为核心、为何 Maintenance.Api 降为 v0、JWT 认证、PAD、本地优先/云待租户、为何不依赖 Teams）；
- 一条命令演示 + 5 步操作脚本；
- 测试报告与 CI 链接；关键截图；3–5 分钟视频；
- 真实问题复盘（可以来自你的实际经历）：
  - PAD 断点导致误判、Excel 表头开关导致 0 列、CSV 少表头；
  - 审批关联合规（Pending/Rejected 不能关闭）与重开重新审批；
  - 并发版本号解决静默覆盖、TicketNumber 唯一冲突重试；
  - 审阅代码后发现 Maintenance.Api 领域太薄，果断把核心切到 DataversePrototype，并复用前者认证代码补齐 JWT——一次基于证据的架构纠偏；
  - 为什么没有把 Teams/Graph 硬塞进最终项目（无租户、避免假集成）——这是 C 方向“技术顾问”判断力的体现。
- 边界清单（诚实但主动）：本地优先、租户就绪；M365 仅为历史预研/附录；哪些是真实跑通。

---

## 7. 面试表达模板

> “这是一个设备维保工单闭环平台 OpsDesk。业务上从报修、派单、处理、审批到关闭和日报归档，我把原来的电话/Excel 流程做成可审计系统。技术上核心是 .NET 10 Minimal API + EF Core + SQLite/PostgreSQL + JWT/RBAC，审批、范围、并发规则有 73+ 个测试保证；管理台是我自己做的本地 Web 应用；自动化用 Power Automate Desktop 读取导出文件生成日报和高优先级清单。项目早期我做过 Maintenance.Api + Teams/Graph mock 的 v0，但审阅代码后发现它工单领域太薄，就把业务规则沉淀到 DataversePrototype，最终以它为核心升级成 OpsDesk，并复用 v0 的 JWT/认证代码补齐真实登录；M365 因无租户只作为附录/未来扩展。最大的取舍是：我没有为了技术栈看起来多而保留两套后端，而是把规则收敛到一个核心服务，再用本地 PAD 和业务文档完成闭环。这个项目让我能独立从业务梳理、建模、接口、测试、部署到演示完整负责。”

---

## 8. 方向确认（已选 C）

你已确认：**C. 全栈业务应用 / 技术顾问**，并明确当前没有 M365 开发者/租户订阅。因此本 Brief 按以下口径冻结：

- **核心**：`DataversePrototype` 升级为 **OpsDesk**（System of Record）；从 `Maintenance.Api` 复用 JWT/登录/角色策略补齐真实认证；`Maintenance.Api` 保留为 v0/M365 预研；
- **界面**：OpsDesk 本地管理工作台（JWT 登录），不依赖 Teams；
- **自动化**：PAD 导出/日报/高优先级/归档；
- **交付亮点**：业务分析、架构/ADR、端到端演示、诚实边界；
- **M365**：只作为历史预研/附录与 Stretch，不作为 Must-have；
- **PL-900 与视频**：PL-900 视岗位需要再定；3–5 分钟演示视频建议最终录，属于作品证据，不是负担。

若以后拿到 M365 租户，再在 Stretch 中把 Teams/Graph 适配到核心 API；当前不阻塞。
