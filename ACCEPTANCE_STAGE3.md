# 阶段三验收报告（Power Platform 设计 + 本地原型/审批工作台 + 一键演示，无租户版）

- 日期：2026-12-16
- 基线：`main`（Week17 PR #18 合并提交 `1153083`；收口前 main CI run **#55 success**）
- 结论：**阶段三（无租户版）通过**。Power Platform 设计（Dataverse 四表 v2 + v2.1/v2.2/v2.3 规则、许可/环境/ALM 全景）、本地 PAD 三条流、本地 Dataverse 原型与审批工作台、PAD↔API 对账与一键演示全部完成并有证据；真实云端 Power Platform / Dataverse 实操因无租户保持「待租户」；PL-900 模块 3–4 自测与 5–8 分钟演示视频按计划后置；未伪造任何云端运行结果。
- 标签：`v0.3-stage3-local`
- 最终项目方向：**C（全栈业务应用 / 技术顾问）**——核心为 `Maintenance.Api`；工作台 / PAD / 业务分析为 Must-have；M365 为附录/Stretch。详见 [FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md)。

> **后续修订（2026-12-16，Week19 开工前）**：检查两套后端实际代码后，最终核心调整为 **`DataversePrototype` 升级为 OpsDesk（System of Record）**；`Maintenance.Api`/Teams/Graph 保留为 v0 与 M365 预研附录；认证代码从 Maintenance.Api 复用到 OpsDesk。本报告的阶段三验收范围、证据与结论不变，仅“最终核心”一项以更新后的 [FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md) 为准；M365 仍不作为完成条件。

## 1. 验收范围与边界

| 维度 | 本阶段范围 | 边界（诚实声明） |
| --- | --- | --- |
| Power Platform 设计 | 全景、许可分级、环境与 ALM、到期应对；Dataverse 四表 v2 + v2.1/v2.2/v2.3 规则 | 云端 Dataverse 环境/解决方案未创建（无租户） |
| PAD 桌面流 | 原生动作版日报、脚本版日报、Excel 高优先级流 | 全部在本机 PAD 真实跑通；未发布到云端/无人值守 |
| 本地原型 | .NET 10 Minimal API + EF Core SQLite：四表/六关系/BR-01~03/v2.1 范围与字段权限/v2.2 迁移/并发/重开/v2.3 工作台与用户范围 | `X-Demo-User` 为演示身份，不是生产认证 |
| 审批工作台 | 原生静态页 `/demo.html`：身份切换、High+未闭环、审批/驳回/关闭/重开/重发、409 子错误码可见 | 无前端框架、无生产登录；非 Admin 按钮禁用 |
| 自动化/对账 | `verify-pad-high-open.ps1`（脚本）与 `PadCsvConsistencyTests`（dotnet test/CI）；`run-local-demo.ps1` 一键演示 | 对账基于样例 CSV 与种子数据 `1,5,7` |
| 测试/CI | 全解决方案 189/189；原型 73/73；main CI #55 success（三 job） | 真实租户相关能力无端到端云上测试 |
| 交付/文档 | 验收报告、README、追踪表 Week1–18、截图与 5 步演示脚本 | PL-900 自测与演示视频仍后置 |

## 2. 逐项验收

| # | 要求 | 结果 | 证据 |
| --- | --- | --- | --- |
| 1 | Power Platform 全景 / 许可 / 环境与 ALM | ✅ | [docs/powerplatform-fundamentals.md](docs/powerplatform-fundamentals.md)；许可分级、Developer Plan/Dataverse for Teams 不再新建的应对、环境策略与导入导出 ALM |
| 2 | Dataverse 四表模型 v2 + 规则补充 | ✅ | [docs/powerplatform-data-model.md](docs/powerplatform-data-model.md)：`mnt_User/mnt_Ticket/mnt_TicketHistory/mnt_Approval`、6 关系、Choice、安全角色矩阵、§1.9 v2.1/v2.2/v2.3 补充规则（部门范围、字段权限、审批↔关闭、降级取消、重开重审批、关闭 409 细分、并发、编号冲突、工作台/用户范围） |
| 3 | PAD 三条流 | ✅ 本机实测 | ① 原生动作版 `TicketDailyReport`（34 动作，输出 6/2/2/2/3/5，已清断点，截图 [pad-flow-native.png](docs/images/pad-flow-native.png)）；② 脚本版 `samples/powerplatform/generate-daily-report.ps1`（同输出，截图 [pad-flow-working.png](docs/images/pad-flow-working.png)）；③ Excel 流 `HighPriorityOpenTickets`（9 动作，读 xlsx → High 且未闭环 → 3 行 CSV + 归档，见 [docs/pad-excel-flow.md](docs/pad-excel-flow.md)、[high-priority-open-2026-12-13.csv](high-priority-open-2026-12-13.csv)） |
| 4 | 本地原型 v2.3（迁移、规则、并发、错误码） | ✅ | [docs/dataverse-prototype.md](docs/dataverse-prototype.md)；EF Core 迁移 `Data/Migrations/InitialCreate`（启动 `Database.Migrate()`，不再 `EnsureCreated`）；BR-01/02/03；v2.1 部门范围/字段级权限/审批生命周期/降级取消；v2.2 重开 High 重新审批、`mnt_Version` 乐观并发、TicketNumber 并发重试、关闭 409 细分 `approval_pending`/`approval_rejected`/`approval_missing`；v2.3 `/api/users` 范围收窄（Employee 自己 / Engineer 本部门 / Admin 全部） |
| 5 | 最小审批工作台与截图 | ✅ 浏览器实测 | [src/DataversePrototype/wwwroot/demo.html](src/DataversePrototype/wwwroot/demo.html)（原生静态页，无框架）：身份切换、High + 未闭环 `#1/#5/#7`、审批通过/驳回/关闭/重开/重发、结果区显示 `409 approval_pending` 等；截图见 [admin 列表](docs/images/demo-workbench-admin.png)、[409 子错误码](docs/images/demo-workbench-409-approval-pending.png)、[审批后关闭成功](docs/images/demo-workbench-closed.png) |
| 6 | 一键演示与 PAD↔API 对账 | ✅ 本机实测 | [scripts/run-local-demo.ps1](scripts/run-local-demo.ps1)：构建 → 空库迁移启动 → `/health` → `/demo.html` 200 → 对账 PASS `1,5,7` → 打印工作台地址；默认退出清理进程，`-KeepRunning` 保留（实测脚本退出后 `/health` 仍 Healthy）。[scripts/verify-pad-high-open.ps1](scripts/verify-pad-high-open.ps1) 正向 PASS、预期不一致 FAIL；`PadCsvConsistencyTests` 随 `dotnet test`/CI 自动跑 |
| 7 | 测试与 CI | ✅ | `tests/DataversePrototype.Tests` **73/73**（Model 2 + Service 41 + API 19 + Migration 1 + Reliability 9 + PadCsv 1）；全解决方案 **189/189**（Maintenance.Api 70 + GraphDemo 12 + TicketBot 34 + DataversePrototype 73）；main CI run **#55 success**，三 job：Build/Test/Coverage、Teams Tab Build、Docker Build/Health Smoke |
| 8 | 文档、追踪表与 5 步演示脚本 | ✅ | README 阶段三入口 + 一键演示 + 截图 + Brief 链接；[docs/dataverse-prototype.md](docs/dataverse-prototype.md) v2.3 §10「5 步演示脚本」；[docs/m365-setup.md](docs/m365-setup.md) 追踪表 Week1–17（第 83–87 项为 Week17）；Desktop 工作区 `学习进度追踪表.xlsx` 已更新至 Week18 |
| 9 | 最终项目方向与 Brief | ✅ | 方向 **C** 已确认；[FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md)（核心 `Maintenance.Api`、System of Record、Must-have/Should-have/Stretch/明确不做、Week19–24 路线）；README 写明方向行 |
| 10 | PL-900 模块 3–4 自测、5–8 分钟演示视频 | ⏸ 后置 | 按用户决定后置；不伪造录制/考试成绩 |

## 3. 证据索引

### 3.1 报告与文档

- 阶段一/二：[ACCEPTANCE_STAGE2.md](ACCEPTANCE_STAGE2.md)（阶段二，tag `v0.2-stage2-code`）
- 阶段三（本报告）：`ACCEPTANCE_STAGE3.md`，tag `v0.3-stage3-local`
- 最终项目 Brief：[FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md)
- 原型与规则： [docs/dataverse-prototype.md](docs/dataverse-prototype.md)
- Dataverse 模型与 PAD： [docs/powerplatform-data-model.md](docs/powerplatform-data-model.md)、[docs/pad-excel-flow.md](docs/pad-excel-flow.md)、[docs/powerplatform-fundamentals.md](docs/powerplatform-fundamentals.md)
- 总索引与运行： [README.md](README.md)；[docs/m365-setup.md](docs/m365-setup.md)（含追踪表 1–87 项）。

### 3.2 一键复现

```powershell
# 全解决方案测试（Release）
dotnet test DotNetM365Learning.sln -c Release

# 一键演示（默认退出清理 API 进程；-KeepRunning 保留工作台）
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning
# 浏览器打开 http://127.0.0.1:18090/demo.html
```

### 3.3 测试数字（当前仓库状态）

| 测试项目 | 数量 | 说明 |
| --- | --- | --- |
| Maintenance.Api.Tests | 70 | 认证/权限/安全/健康检查/Graph+SharePoint mock |
| GraphDemo.Tests | 12 | 假令牌 + 假 HTTP Handler |
| TicketBot.Tests | 34 | 命令解析/卡片/API 客户端/回复/超时扫描/会话存储 |
| DataversePrototype.Tests | 73 | 迁移/模型/规则/范围/字段权限/审批生命周期/重开/并发/错误码/静态工作台/PAD CSV 对账 |
| **合计** | **189** | 全解决方案绿；覆盖率门禁 Services+Security ≥ 70%（当前 92.52%） |

### 3.4 CI 与标签

- 收口前 main：`1153083`，CI run **#55 success**（[run 链接](https://github.com/miiikol/Test-Project-.NET-/actions/runs/49739372705)）。
- 阶段三标签：`v0.3-stage3-local`（收口提交合并到 main 后打 tag）。
- CI 三个 job：`Build / Test / Coverage`、`Teams Tab Build`、`Docker Build / Health Smoke`。

### 3.5 关键截图

| 截图 | 内容 |
| --- | --- |
| ![admin 列表](docs/images/demo-workbench-admin.png) | 工作台 admin 视角：High + 未闭环 `#1 #5 #7`，选中 `#1`（Pending 审批） |
| ![409 approval_pending](docs/images/demo-workbench-409-approval-pending.png) | 直接关闭 `#1` → 红色结果区显示 `409 approval_pending` |
| ![审批后关闭成功](docs/images/demo-workbench-closed.png) | 审批通过后再关闭 → `HTTP 200 关闭工单成功`，状态 `Closed` |

PAD 与阶段二截图：

| 截图 | 内容 |
| --- | --- |
| ![PAD 原生日报](docs/images/pad-flow-native.png) | PAD 原生动作流 `TicketDailyReport`（34 动作）运行结果 |
| ![PAD 脚本日报](docs/images/pad-flow-working.png) | PAD 脚本版日报运行结果 |
| ![Teams Tab 工单定位](docs/images/teams-tab-ticket-focus.png) | 阶段二：Bot 卡片跳转 Tab `?ticket=1`（本地 Playground） |
| ![Bot 工单卡片](docs/images/bot-playground-card.png) | 阶段二：Playground 渲染工单卡片 |

## 4. 边界与诚实声明

- **云上 Power Platform / Dataverse 未实操**：无 M365/Entra 租户，Dataverse 环境、解决方案导入导出、DLP、Copilot Studio 等保持「待租户」设计，不伪造运行结果。
- **Power Platform 规则原型边界**：`X-Demo-User` 是本地演示身份头，不是生产认证；部门/BU 用 `mnt_Department` 文本近似，无真正 Business Unit 层级；`Cancelled` 为 v2.1 原型扩展；并发是应用层整型 `mnt_Version`，Dataverse 对应的是行版本/ETag 或并发插件；`TicketNumber = Max+1` 唯一约束重试仅适用于 SQLite 单机演示（云端应使用自动编号列）。
- **事务与迁移边界**：服务内多步写仍以单次 `SaveChanges` 语义为主，未显式包事务（如后续要求强一致可补显式事务与回滚测试）；原型迁移只有 `InitialCreate`，旧 `EnsureCreated` 库没有 `__EFMigrationsHistory`，需删库重建或补 baseline（`run-local-demo.ps1` 每次使用全新临时空库规避）。
- **工作台边界**：原生静态页无生产登录；非 Admin 操作按钮禁用；用于本地演示与规则展示。
- **M365 / Teams / Graph**：作为历史预研与作品集附录保留；无租户，真实邮件/日历/SharePoint/Teams 侧载/SSO/Bot 渠道与 Copilot 渠道均「待租户」。按最终项目方向 C，M365 不作为 Must-have，仅附录/Stretch。
- **架构取舍**：仓库中同时存在 `Maintenance.Api`（JWT/RBAC/附件/OpenAPI/Docker/CI 核心）与 `DataversePrototype`（审批规则/并发/迁移/工作台/对账设计参考）；最终项目以 `Maintenance.Api` 为唯一 System of Record，`DataversePrototype` 仅作设计验证器与 UI 参考，不作为第二个后端并行接入主流程（理由见 [FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md) §3）。
- **后置项**：PL-900 模块 3–4 与自测、5–8 分钟演示视频按用户决定后置，不阻塞阶段三收口。

## 5. 复盘

### 5.1 做得好的

- **无租户也能真跑**：PAD 原生/脚本/Excel 三条流均在本机真实运行；本地原型把四表规则、迁移、并发、错误码、工作台做成可复现闭环；PAD↔API 对账从手工脚本升级为 `dotnet test`/CI 自动测试。
- **证据链完整**：每一周都有验收报告、测试数字、CI run、截图与冒烟输出；README / 追踪表 / 任务文档数字一致（189/189、73/73）。
- **边界诚实**：云端、M365、PL-900、视频等未做项明确标注「待租户/后置」，没有伪造云端截图或考试结果。
- **及时收敛方向**：Week18 明确最终项目方向 C 与唯一 System of Record，不再用横向功能堆叠消耗时间。

### 5.2 待改进

- 两个工单后端长期并存会增加理解成本；下一步需要把审批/并发/错误码规则迁入 `Maintenance.Api` 并补业务分析/架构/ADR。
- 显式事务、回滚测试、演示视频与 PL-900 自测仍未完成；按最终项目 Brief 的 Should-have/最终阶段安排处理。
- `run-local-demo.ps1` 会在 `%TEMP%` 留下临时 SQLite 文件（功能无影响，可在脚本中后续清理）。

### 5.3 如果拿到租户（Tenant Sprint 第一步）

1. 完成 M365/Entra 开发者租户与应用注册；配置管理员同意与测试许可。
2. 创建 Power Platform 环境，导入手工搭建的 Dataverse 四表模型为托管解决方案，验证导入另一环境依赖完整与 DLP 策略不阻断业务连接器。
3. 把真实租户相关项（Entra SSO、Graph 邮件/日历/SharePoint 归档、Teams 侧载、Bot 渠道）按既有 mock 接口逐个接通，并同步更新验收报告。

## 6. 下一阶段（最终实战项目）

- **方向**：C（全栈业务应用 / 技术顾问），2026-12-16 已确认。
- **System of Record**：`Maintenance.Api`；后续周次把 `DataversePrototype` 的 High 审批、重开重审批、版本并发、409 子错误码迁入；`DataversePrototype` 保留为设计/规则与工作台参考，不并行作为第二后端。
- **Must-have**：核心 API（JWT/RBAC、审批、并发、迁移、OpenAPI）；本地管理台（JWT 登录、角色视图、审批/关闭/重开、错误码）；PAD 自动化（API 导出 → 日报/高优先级/归档）；业务分析与交付文档（AS-IS/TO-BE、角色矩阵、KPI、ADR）；工程交付与证据（一键运行、Docker、CI、测试、README、演示、视频）。
- **M365**：附录/Stretch，不作为 Must-have；PL-900 与视频视岗位/最终阶段需要处理。
- 详细路线与清单见 [FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md)（Week19–24）。

## 7. 关联

- 阶段二验收：[ACCEPTANCE_STAGE2.md](ACCEPTANCE_STAGE2.md)
- 最终项目 Brief：[FINAL_PROJECT_BRIEF.md](FINAL_PROJECT_BRIEF.md)
- 原型说明：[docs/dataverse-prototype.md](docs/dataverse-prototype.md)
- Power Platform 与 PAD：[docs/powerplatform-data-model.md](docs/powerplatform-data-model.md)、[docs/pad-excel-flow.md](docs/pad-excel-flow.md)、[docs/powerplatform-fundamentals.md](docs/powerplatform-fundamentals.md)
- 一键演示脚本：[scripts/run-local-demo.ps1](scripts/run-local-demo.ps1)、[scripts/verify-pad-high-open.ps1](scripts/verify-pad-high-open.ps1)
