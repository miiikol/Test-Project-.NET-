# Power Platform：Dataverse 四表模型 v2 + PAD 桌面流（读 CSV → 生成日报）

> 边界：2026-12-15 无 M365/Entra 租户，无法创建标准试用环境或 Dataverse（见 [powerplatform-fundamentals.md](powerplatform-fundamentals.md)）。
> 本文的 Dataverse 模型是**设计稿 v2（待租户落地）**；PAD 部分为**本机真实跑通**（脚本版）与**原生动作版修复蓝图（待本机 GUI 应用）**。
> 不伪造云端环境或未执行的运行结果。

## 1. Dataverse 四表模型 v2（设计稿，待租户落地）

> 命名规范：表与自定义列统一 `mnt_` 前缀；主键用 Dataverse 自动生成的 GUID，业务显示用 `mnt_TicketNumber`；
> Choice 的内部值用英文，显示标签用中文。模型映射自 Maintenance.Api 的工单域，原计划差旅 4 表改为维修工单域以与项目一致。

### 1.1 四张表

| 表（逻辑名） | 用途 | 关键列 |
| --- | --- | --- |
| `mnt_Ticket` | 工单主表 | `mnt_TicketNumber`（自动编号/文本）、`mnt_Title`、`mnt_Device`、`mnt_Status`（Choice: Open/InProgress/Closed）、`mnt_Priority`（Choice: High/Medium/Low）、`mnt_Requester`（Lookup→mnt_User）、`mnt_Assignee`（Lookup→mnt_User）、`mnt_CreatedAt`、`mnt_ClosedAt`、`mnt_ApprovalRequired`（Yes/No） |
| `mnt_TicketHistory` | 工单变更历史 | `mnt_Ticket`（Lookup→mnt_Ticket）、`mnt_Action`（Choice: Created/Assigned/StatusChanged/Commented/Closed）、`mnt_ChangedBy`（Lookup→mnt_User）、`mnt_ChangedAt`、`mnt_Note` |
| `mnt_User` | 员工/工程师/管理员 | `mnt_EmployeeNo`（文本/自动编号）、`mnt_Name`、`mnt_Email`、`mnt_Role`（Choice: Employee/Engineer/Admin）、`mnt_Department`（Choice 或文本） |
| `mnt_Approval` | 审批记录 | `mnt_Ticket`（Lookup→mnt_Ticket）、`mnt_Approver`（Lookup→mnt_User）、`mnt_Decision`（Choice: Pending/Approved/Rejected）、`mnt_Comment`、`mnt_DecidedAt` |

> `mnt_User` 是教学用自定义表，便于练建模；真实项目可映射到系统 `systemuser`，见 1.8 自问。

### 1.2 Choice 取值

| 列 | 内部值（英文） | 显示标签（中文） |
| --- | --- | --- |
| `mnt_Status` | `Open` / `InProgress` / `Closed` | 待处理 / 处理中 / 已关闭 |
| `mnt_Priority` | `High` / `Medium` / `Low` | 高 / 中 / 低 |
| `mnt_Action` | `Created` / `Assigned` / `StatusChanged` / `Commented` / `Closed` | 创建 / 指派 / 状态变更 / 备注 / 关闭 |
| `mnt_Role` | `Employee` / `Engineer` / `Admin` | 员工 / 工程师 / 管理员 |
| `mnt_Decision` | `Pending` / `Approved` / `Rejected` | 待审批 / 通过 / 驳回 |

### 1.3 关系与级联

```mermaid
erDiagram
  mnt_User ||--o{ mnt_Ticket : "Requester (必填)"
  mnt_User ||--o{ mnt_Ticket : "Assignee (可选)"
  mnt_Ticket ||--o{ mnt_TicketHistory : "含"
  mnt_User ||--o{ mnt_TicketHistory : "ChangedBy"
  mnt_Ticket ||--o{ mnt_Approval : "含"
  mnt_User ||--o{ mnt_Approval : "Approver"
```

| 关系 | 类型 | 必填 | 删除父记录行为 | 说明 |
| --- | --- | --- | --- | --- |
| `mnt_User` → `mnt_Ticket`（Requester） | 1:N | 是 | Restrict（限制） | 还有工单的用户不能删 |
| `mnt_User` → `mnt_Ticket`（Assignee） | 1:N | 否 | Remove Link（清空引用） | 负责人离职/删除时工单保留 |
| `mnt_Ticket` → `mnt_TicketHistory` | 1:N | 是 | Restrict（限制） | 保护审计轨迹，不随工单删 |
| `mnt_User` → `mnt_TicketHistory`（ChangedBy） | 1:N | 否 | Remove Link | 历史保留 |
| `mnt_Ticket` → `mnt_Approval` | 1:N | 是 | Restrict | 审批记录保留 |
| `mnt_User` → `mnt_Approval`（Approver） | 1:N | 是 | Restrict | 审批人不可误删 |

> 同一张 `mnt_Ticket` 上有两个指向 `mnt_User` 的 Lookup，关系/导航名要区分（如 `mnt_Requester` 与 `mnt_Assignee`），
> 表单与视图里用不同显示名，避免混淆。

### 1.4 业务规则（≥3 条，写清条件 → 动作）

| 编号 | 条件 | 动作 / 效果 |
| --- | --- | --- |
| **BR-01** | `mnt_Status = Closed` | `mnt_ClosedAt` 必填；关闭后禁止修改 `mnt_Title` / `mnt_Device` / `mnt_Priority` / `mnt_Assignee`（锁定或提示） |
| **BR-02** | `mnt_Status = InProgress` | `mnt_Assignee` 必填 |
| **BR-03** | `mnt_Priority = High` 且 `mnt_Status = Open` | `mnt_ApprovalRequired = Yes`，或提示创建审批记录 |
| **BR-04**（可选） | `mnt_Status` 从 `Closed` 改回其他 | 清空 `mnt_ClosedAt`，仅允许管理员重开 |

**业务规则 vs 计算列 vs 插件/流的取舍：**

- 简单校验、必填、字段锁定 → **Business Rule**；
- 只读派生值 → **Calculated Column**（例：`mnt_DisplayName = mnt_TicketNumber + " - " + mnt_Title`）；
- 不要尝试把 `NOW()` 之类时间逻辑硬塞进计算列，超时判断交给流或视图；
- 跨表、复杂事务、外部调用 → 插件或 Power Automate。

### 1.5 安全角色矩阵

| 表 / 操作 | Employee | Engineer | Admin |
| --- | --- | --- | --- |
| `mnt_Ticket` | 创建；读自己的；改自己未关闭的描述 | 读写指派给自己的 / 全部 Open+InProgress；改状态、负责人 | 全部；关闭 / 重开；删除受限 |
| `mnt_TicketHistory` | 读自己工单的历史 | 创建 / 读 | 全部 |
| `mnt_User` | 读自己 | 读（业务需要） | 读写（有限） |
| `mnt_Approval` | 读自己工单的审批 | 读 / 发起 | 审批 / 全部 |

**记录范围（Record-level scope）设计：**

- Employee 用 **User** 范围（只看自己创建的）；Engineer 用 **Business Unit** 范围（看本部门）；
  Admin 才用 **Organization**；
- 不给所有角色 Organization：会造成跨部门数据泄露；
- **Delete 默认不给**普通角色（Employee/Engineer 只能改状态或描述，不能删工单）。

### 1.6 审计与命名

- **表/列前缀**：统一 `mnt_`；**主键**由 Dataverse 生成 GUID，业务编号用 `mnt_TicketNumber`；
- **Choice**：内部值英文，显示标签中文；schema name 不允许中文或空格；
- **开启审计**：`mnt_Ticket` 的 `mnt_Status` / `mnt_Priority` / `mnt_Assignee` / `mnt_ClosedAt`；
  `mnt_Approval` 的 `mnt_Decision` / `mnt_Approver`；
- **审计保留**：默认按环境/合规要求保留一段时间（如 90 天）；管理员可查 Audit History，普通用户不可见。

### 1.7 与现有 SQLite 实体的映射

| SQLite（Maintenance.Api） | Dataverse v2 | 备注 |
| --- | --- | --- |
| `Tickets.Id` | `mnt_Ticket.mnt_TicketNumber` | 迁移时保留原编号便于对照 |
| `Tickets.Title` | `mnt_Ticket.mnt_Title` | 直接映射 |
| `Tickets.Device` | `mnt_Ticket.mnt_Device` | 当前为文本；后续可拆 `mnt_Asset` 查找 |
| `Tickets.Status` | `mnt_Ticket.mnt_Status` | 字符串 → Choice |
| `Tickets.CreatedAt` | `mnt_Ticket.mnt_CreatedAt` | 注意时区换算 |
| `StatusHistory` | `mnt_TicketHistory` | 逐条迁移 |
| `Tickets.ClosedAt/ClosedBy` | `mnt_Ticket.mnt_ClosedAt` / `mnt_ClosedBy`（可映射 `mnt_Assignee` 或扩展） | 关闭信息 |
| `Users` | `mnt_User` | 真实项目映射到 `systemuser` |

### 1.8 设计评审自问

1. **为什么用自定义 `mnt_User` 而不是直接 `systemuser`？** 教学先练建模；真实项目应复用 `systemuser`，
   迁移时把 `mnt_User.mnt_Email` 映射到 `systemuser.domainname`，`mnt_Role` 改由安全角色承载。
2. **两个 `mnt_User → mnt_Ticket` 的 Lookup 怎么区分？** 关系/导航名分 `Requester` 与 `Assignee`，
   表单里显示为「报修人」「负责人」。
3. **Closed 后不准编辑靠业务规则还是安全角色？** 字段锁定用业务规则（BR-01）；权限边界用安全角色；两者配合。
4. **托管解决方案里业务规则改错怎么回滚？** 通过解决方案层（Solution Layer）删除上层托管层并发布上一版本，
   或在开发环境修正后重新导出托管 solution 升级。

## 2. PAD 桌面流：读 CSV → 生成日报

### 2.1 目标与输入输出

- 输入：`samples/powerplatform/tickets.csv`（UTF-8），报告日期 `ReportDate`。
- 处理：按报告日期筛选当天创建的工单，统计状态分布、优先级分布、当日关闭数、未闭环数。
- 输出：`daily-report-<ReportDate>.md`（Markdown 日报）。

### 2.2 变量

| 变量 | 类型 | 说明 |
| --- | --- | --- |
| `CsvPath` | 文本 | CSV 绝对路径 |
| `ReportDate` | 文本 `yyyy-MM-dd` | 报告日期 |
| `Rows` | 数据表 | `Read from CSV file` 的输出 |
| `NewCount` / `OpenCount` / `InProgressCount` / `ClosedNewCount` | 数字 | 当日新建与状态分布 |
| `ClosedDateCount` | 数字 | 当日关闭数 |
| `UnclosedCount` | 数字 | 未闭环累计（Open + InProgress） |
| `ReportPath` | 文本 | 输出文件路径 |

### 2.3 预期输出（基于样例 CSV，`ReportDate=2026-12-13`）

每次运行应得到 **6 / 2 / 2 / 2 / 3 / 5**（新建 6、待处理 2、处理中 2、已关闭 2、当日关闭 3、未闭环累计 5）与 6 行明细：

```markdown
# 设备维修日报 2026-12-13

- 当日新建工单：6
- 状态分布：待处理 2 / 处理中 2 / 已关闭 2
- 当日关闭：3
- 未闭环（Open + InProgress）累计：5

## 当日新建明细
| # | 标题 | 设备 | 状态 | 优先级 |
| --- | --- | --- | --- | --- |
| 2 | 传送带跑偏 | EQ-007 | 处理中 | 中 |
| 4 | 打印机卡纸 | PRN-02 | 已关闭 | 低 |
| 5 | 冷却塔水泵渗漏 | EQ-021 | 待处理 | 高 |
| 6 | 包装线光电传感器失灵 | EQ-033 | 处理中 | 中 |
| 7 | 配电柜温度偏高 | EQ-040 | 待处理 | 高 |
| 8 | 叉车轮胎磨损 | EQ-012 | 已关闭 | 低 |
```

## 3. 本机执行状态

### 3.1 脚本版（已跑通，保留）

- 流：`TicketDailyReport_PowerShell`（PAD 动作：运行 PowerShell 脚本）。
- 脚本：`samples/powerplatform/generate-daily-report.ps1`。
- 运行输出（2026-12-15 复跑）：

  ```text
  Report written: D:\work\dotnet-m365-learning\daily-report-2026-12-13.md
  NewToday=6 Open=2 InProgress=2 Closed=2 ClosedOnDate=3 Unclosed=5
  ```

- 截图：`docs/images/pad-flow-working.png`。
- 结论：PAD 做编排 + PowerShell 做 CSV 计算，1 个动作，适合交付/维护。（注：脚本版原先的 `无标题` 流已重命名为 `TicketDailyReport_PowerShell`。）

### 3.2 原生动作版（修复蓝图；需在本机 PAD GUI 应用并截图）

> 旧流 `TicketDailyReport` 是手工拖拽的 21 步草稿，存在三个问题：**计数变量在筛选之前**、**6 个调试「显示消息」**、
> **缺少 For each 明细与追加写**。修复后在 PAD 里重命名为 `TicketDailyReport_Native`，保留脚本版。
> 说明：PAD 的流编辑/重命名/截图只能在图形界面完成（底层是编码包，不手改），本仓库不伪造原生版运行截图。

修复步骤（对应 WEEK13_GUIDE §5.2）：

1. **重命名**：控制台 → 桌面流 `TicketDailyReport` → 重命名 `TicketDailyReport_Native`。
2. **删调试消息**：删除 10/12/14/16/18/20 的「显示消息」，只保留结尾一个汇总提示。
3. **删除并重建计数变量**（必须在 6 个「筛选数据表」之后）：
   - `%NewToday.RowsCount%` → `NewCount`（6）
   - `%NewOpen.RowsCount%` → `OpenCount`（2）
   - `%NewInProgress.RowsCount%` → `InProgressCount`（2）
   - `%NewClosed.RowsCount%` → `ClosedNewCount`（2）
   - `%ClosedOnDate.RowsCount%` → `ClosedDateCount`（3）
   - `%Unclosed.RowsCount%` → `UnclosedCount`（5）
   - 若 `RowsCount` 不识别：用「将数据表列检索到列表中」取 `status` 列，再 `%List.Count%`。
4. **写汇总**（路径 `D:\work\dotnet-m365-learning\daily-report-2026-12-13.md`，UTF-8）：
   - 第 1 个「将文本写入文件」：覆盖写入标题 + 6 个汇总数字 + 空行 + `## 当日新建明细` + 表头/分隔行；
   - 后续写入全部选 **追加内容**。
5. **明细循环**：
   - 「对于每个」迭代 `%NewToday%`，当前项 `CurrentTicket`；
   - 循环体内用 **Switch** 处理 `%CurrentTicket['status']%`：Open→待处理、InProgress→处理中、Closed→已关闭 → `StatusLabel`；
   - Priority 同理：High→高、Medium→中、Low→低 → `PriorityLabel`；
   - 追加写一行：`| %CurrentTicket['ticketId']% | %CurrentTicket['title']% | %CurrentTicket['device']% | %StatusLabel% | %PriorityLabel% |`；
   - 循环外「显示消息」："日报已生成"。
6. **验收**：输出与 3.1 一致（6/2/2/2/3/5 + 6 行明细）；截图存 `docs/images/pad-flow-native.png`。

> 状态：**待本机 GUI 操作**（重命名 + 拖拽 + 运行 + 截图）。脚本版已保底，原生版可按上面步骤在 PAD 中补齐。

## 4. PL-900

PL-900 模块 1–2 笔记与自测见 [pl-900-notes.md](pl-900-notes.md)。

## 5. 关联

- Power Platform 全景 / 许可 / 环境 / ALM：[powerplatform-fundamentals.md](powerplatform-fundamentals.md)
- 阶段二架构与 Tenant Day 清单：[stage2-architecture.md](stage2-architecture.md)
- 现有 API 数据模型见 `src/Maintenance.Api/Data`。
