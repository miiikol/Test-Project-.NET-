# ADR-0001：核心后端选择——OpsDesk（DataversePrototype）为 System of Record

- 状态：Accepted
- 日期：2026-12-16
- 决策人：项目作者
- 相关文档：[FINAL_PROJECT_BRIEF.md](../../FINAL_PROJECT_BRIEF.md)、[docs/business-analysis.md](../business-analysis.md)、[docs/dataverse-prototype.md](../dataverse-prototype.md)

## 背景（Context）

仓库里有两个都能处理工单的后端：

| | `Maintenance.Api`（v0） | `DataversePrototype`（原型，现升级为 OpsDesk） |
| --- | --- | --- |
| 已有能力 | JWT/RBAC、PBKDF2、登录限流、安全响应头、附件、OpenAPI/Scalar、Docker/Compose、70 测试、Teams Tab/Bot/Graph mock 集成 | 四表模型与 EF 迁移、BR-01/02/03、部门范围、字段级权限、审批↔关闭联动、重开 High 重新审批、High 降级取消审批、`mnt_Version` 乐观并发、TicketNumber 并发重试、关闭 409 细分错误码、原生审批工作台 `/demo.html`、PAD↔API 对账、73 测试 |
| 缺口 | 工单领域很薄：`Ticket` 仅 `Id/Title/Device/Status/CreatedAt`；服务只有 Create/Update/Close；没有 Priority、Requester/Assignee、Department、Approval、Version、重开、状态流转 | 认证曾是 `X-Demo-User` 演示头；无 OpenAPI/Docker/附件；与 Teams 未接 |

最终项目方向已定为 **C：全栈业务应用 / 技术顾问**（见 Brief）。M365/Teams 无租户、不作为 Must-have。因此必须回答一个架构问题：**唯一 System of Record 是哪一个？** 两个后端长期并行会带来数据/认证/权限两套真相，演示与面试叙事也会失焦。

## 决策（Decision）

1. **以 `DataversePrototype` 升级/品牌化为 OpsDesk，作为唯一 System of Record（核心后端）**；保留现有规则、迁移、并发、错误码、工作台与 PAD 对账。
2. **从 `Maintenance.Api` 复用认证思路/代码**：`JwtOptions`、`JwtTokenService`、`IPasswordHasher`/`Pbkdf2PasswordHasher`、`AuthService`、登录合约与端点；`MntUser` 新增 `PasswordHash`，直接用唯一列 `EmployeeNo` 作登录名，不新增 Username 列。
3. **移除默认 `X-Demo-User` 路径**：所有 `/api/*`（除 `/api/auth/login`）要求 Bearer JWT；从 claims 取 `MntUser.Id` 作为 `actorId`，服务层规则与签名保持不变；`/health`、`/demo.html`、`/` 匿名。
4. **`Maintenance.Api`、Teams Tab/Bot、Graph/SharePoint 代码保留为 v0 历史版本与 M365 预研附录**，不参与最终主流程、不再作为 Must-have 演进；现有 70 个 v0 测试继续保留但不改其契约。
5. **本周不改项目目录名**：继续使用 `src/DataversePrototype` 路径以降低认证迁移与重命名的叠加风险；Week20 工作台稳定后再统一品牌/路径。

## 备选方案与代价（Alternatives）

| 备选 | 内容 | 为什么不选 / 代价 |
| --- | --- | --- |
| A. 以 `Maintenance.Api` 为核心，把审批迁入 | 保留其 JWT/OpenAPI/Docker/Teams 优势，把原型的领域模型搬过去 | `Maintenance.Api.Ticket` 领域过薄，迁入等=重写业务核心（6+ 字段、审批历史、版本并发、状态机），还要改 Teams/Bot 契约和 70 个现有测试；风险高、收益低，且 Teams 已因无租户被排除 |
| B. 两个后端并行接进同一流程 | 各自发挥强项，前端/工作台按需调用 | 两套认证、两套数据、两套权限会形成“两套真相”；演示和面试难以讲圆，违反 Single System of Record 原则 |
| C. 以 `DataversePrototype` → OpsDesk 为核心（**已选**） | 复用其完整领域/测试/工作台/PAD 闭环，仅从 v0 借认证代码补齐 JWT | 需要把认证代码适配到 `MntUser` 并改 19 个 API 测试的认证方式；成本可控，规则与业务断言不动 |
| D. 全新重写 | 套用 DDD/Clean Architecture 重新实现 | 时间成本最高，会丢弃已验证的 73 个行为测试与 PAD 证据，不符合求职作品“尽快形成完整闭环”的目标 |

## 后果（Consequences）

### 正面

- 业务闭环完整：报修 → 分配 → 处理 → 高优先级审批 → 关闭 → 重开 → 日报/高优先级清单（PAD）都在一个核心服务与一个工作台上讲得通。
- 真实认证边界：PBKDF2 密码哈希 + JWT Bearer + 401/403/409 ProblemDetails，不再是演示头；服务层 `actorId` 规则零重写，原 73 个行为测试全部保留并按认证契约适配（总计 86）。
- 面试叙事清晰：可以讲“为什么不是两套后端”“为什么选业务内核更完整的原型作为核心”“如何复用 v0 认证而不迁就薄领域”。

### 成本与代价

- 认证代码在仓库内存在两套（`Maintenance.Api` 与 OpsDesk 各自命名空间），短期有重复；Week22 工程化时可评估抽取共享库，但本周不为抽象而抽象。
- ~~`src/DataversePrototype` 命名与 OpsDesk 品牌不一致，作为技术债记录，计划 Week20 统一名称。~~ **2026-12-16（Week20）已完成**：目录/项目/命名空间统一为 `src/OpsDesk.Api`、`tests/OpsDesk.Tests`，数据库文件 `opsdesk.db`；认证与业务规则未改动。
- ~~OpsDesk 仍未补 OpenAPI/Scalar、Docker/Compose、附件等 v0 已有能力；列入后续周次 Must-have/工程化。~~ **2026-12-16（Week20）已补 OpenAPI/Scalar（`/openapi/v1.json`、`/scalar/v1`，声明 JWT Bearer）与 CSV 导出 `GET /api/exports/tickets.csv`（仅 Admin，字段 ↔ KPI/PAD 映射见业务分析 §6.1）**；Docker/Compose、附件仍列 Week22+ 工程化。
- `X-Demo-User` 已移除；旧前端/脚本若仍依赖演示头会得到 401（已同步更新工作台、对账脚本与测试）。

### 后续行动

1. Week19：完成 JWT 登录、工作台登录、业务分析初稿（本 ADR 已落地）。
2. Week20（已完成）：工作台产品化、品牌/目录统一、OpenAPI/Scalar、CSV 导出接口（`opsdesk` 改名，旧 `Maintenance.Api` 未动）。
3. Week21：OpsDesk 导出 → PAD 日报/高优先级/归档闭环。
4. Week22：工程化（Docker Compose、迁移/种子、CI/端到端）。
5. 拿到租户时（Stretch）：再将 Teams/Graph/Entra 适配到 OpsDesk，而非反向迁就 v0。
