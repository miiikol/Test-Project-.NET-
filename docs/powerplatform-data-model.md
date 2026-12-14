# Power Platform：Dataverse 模型初稿 + PAD 桌面流（读 CSV → 生成日报）

> 边界与原则：Power Automate Desktop（PAD）的安装、登录个人账号与录制桌面流都需要**图形界面**，
> 无法在无人值守的命令行里完成。本文提供**可直接照做的模型初稿、桌面流规格、样例输入与预期输出**；
> 真实安装与运行标记「待本机 GUI 操作」，不伪造运行结果。
> Dataverse 模型为**设计初稿**，映射自现有 Maintenance.Api 的 SQLite 实体。

## 1. Dataverse 模型初稿

### 1.1 表结构

| 表（逻辑名） | 用途 | 关键列 |
| --- | --- | --- |
| `Ticket`（工单） | 主表 | `TicketNumber`(自动编号)、`Title`、`Device`(查找 Asset)、`Status`(选项)、`Priority`(选项)、`Description`、`CreatedOn`、`ClosedOn`、`ClosedBy`(查找 User) |
| `Asset`（设备） | 设备台账 | `AssetCode`(主键，如 EQ-001)、`Name`、`Category`、`Location` |
| `TicketStatusHistory`（状态历史） | 状态流转 | `Ticket`(查找)、`FromStatus`、`ToStatus`、`ChangedOn`、`ChangedBy`(查找 User) |
| `ArchiveDocument`（归档文档） | 关闭归档 | `Ticket`(查找)、`FileName`、`ArchiveUrl`、`CreatedOn` |

### 1.2 选项（Choice）取值

| 列 | 值 | 说明 |
| --- | --- | --- |
| `Status` | `Open`(待处理) / `InProgress`(处理中) / `Closed`(已关闭) | 与 API `status` 保持一致 |
| `Priority` | `High`(高) / `Medium`(中) / `Low`(低) | 新增列，便于日报排序 |

### 1.3 关系

```text
Asset 1 ──< Ticket           （一台设备多张工单）
Ticket 1 ──< TicketStatusHistory
Ticket 1 ──< ArchiveDocument
User  1 ──< Ticket (ClosedBy) / TicketStatusHistory (ChangedBy)
```

### 1.4 与现有 SQLite 实体的映射

| SQLite（Maintenance.Api） | Dataverse | 备注 |
| --- | --- | --- |
| `Tickets.Id` | `Ticket.TicketNumber` | 迁移时保留原编号便于对照 |
| `Tickets.Title` | `Ticket.Title` | 直接映射 |
| `Tickets.Device` | `Ticket.Device` → `Asset.AssetCode` | 先建 Asset，再做查找 |
| `Tickets.Status` | `Ticket.Status` | 字符串 → 选项集 |
| `Tickets.CreatedAt` | `Ticket.CreatedOn` | UTC → 本地时区注意换算 |
| `StatusHistory` | `TicketStatusHistory` | 逐条迁移 |
| `Tickets.ClosedAt/ClosedBy` | `Ticket.ClosedOn/ClosedBy` | 关闭信息 |

## 2. PAD 桌面流规格：读 CSV → 生成日报

### 2.1 目标与输入输出

- 输入：`samples/powerplatform/tickets.csv`（UTF-8），报告日期 `reportDate`。
- 处理：按报告日期筛选当天创建的工单，统计状态分布、优先级分布、当日关闭数、未闭环数。
- 输出：`daily-report-<reportDate>.md`（Markdown 日报）。

### 2.2 变量

| 变量 | 类型 | 说明 |
| --- | --- | --- |
| `CsvPath` | 文本 | CSV 绝对路径 |
| `ReportDate` | 文本 `yyyy-MM-dd` | 报告日期 |
| `Rows` | 数据表 | `Read from CSV file` 的输出 |
| `TotalCreated` | 数字 | 当日创建数 |
| `OpenCount` / `InProgressCount` / `ClosedCount` | 数字 | 状态分布 |
| `ClosedToday` | 数字 | 当日关闭数 |
| `ReportPath` | 文本 | 输出文件路径 |

### 2.3 步骤（对应 PAD 动作名）

1. **Read from CSV file**：`CsvPath` → `Rows`（编码 UTF-8）。
2. **Set variable** `ReportDate`（示例 `2026-12-13`）。
3. **For each** `row` in `Rows`：
   - `If` `row.createdAt` 以 `ReportDate` 开头 → `TotalCreated + 1`。
   - `If` `row.status = Open/InProgress/Closed` → 对应计数 +1（仅统计当天的，用日期条件包住）。
   - `If` `row.closedAt` 以 `ReportDate` 开头 → `ClosedToday + 1`。
4. **Set variable** `OpenBacklog` = 全部行中 status ∈ {Open, InProgress} 的数量。
5. **Write text to file**：把结果写入 `daily-report-<ReportDate>.md`（下述模板）。
6. **Display message**：输出 `ReportPath` 便于确认。

> 容错：文件不存在时 `If` 判断并弹窗提示；`createdAt`/`closedAt` 为空时跳过比较；统一 UTF-8，避免中文乱码。

### 2.4 预期输出（基于样例 CSV，`ReportDate=2026-12-13`）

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

> 说明：以上数字由 `samples/powerplatform/tickets.csv` 直接推得，可用来校验桌面流输出是否正确。

## 3. 本机执行步骤（待本机 GUI 操作）

1. 从 Microsoft Store 或官网安装 **Power Automate**（个人账号可直接使用桌面版）。
2. 打开 **Power Automate Desktop** → 新建流 `TicketDailyReport`。
3. 按第 2.3 节动作依次拖拽配置；`CsvPath` 指向 `samples/powerplatform/tickets.csv`。
4. 运行流，检查输出 `daily-report-2026-12-13.md` 与第 2.4 节一致。
5. 录制运行过程，作为 Day 6 证据回填。

## 4. PL-900 模块 1 要点清单

> 学习目标：能说清 Power Platform 的组成与各自定位，为 Dataverse 建模与 PAD 流打基础。

- [ ] Power Platform 五大件：Power Apps、Power Automate、Power BI、Power Pages、Copilot Studio
- [ ] Dataverse：标准表 / 自定义表、列类型、选项集、关系（1:N / N:N）、业务规则
- [ ] 连接器：标准连接器 vs 自定义连接器；触发器 vs 动作
- [ ] Power Automate：云端流 vs 桌面流（RPA）的区别与适用场景
- [ ] AI Builder / Copilot Studio：低代码 AI 能力边界
- [ ] 环境（Environment）与安全角色：开发 / 测试 / 生产隔离
- [ ] 许可与容量：按用户 / 按流 / 容量附加

## 5. 关联

- 阶段二架构与 Tenant Day 清单：[stage2-architecture.md](stage2-architecture.md)
- 现有 API 数据模型见 `src/Maintenance.Api/Data`。
