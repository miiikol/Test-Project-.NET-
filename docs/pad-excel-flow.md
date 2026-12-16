# PAD Excel 流：高优先级未闭环工单导出（Week14 v1，历史证据）

> **Week21 更新说明**：最终演示主流程已切换为 **CSV 实时导出 v2**——`HighPriorityOpenTickets_Live` 直接读取 OpsDesk 导出的 `exports\opsdesk-tickets.csv`（10 列，输出 3 行 `1,5,7` 并归档 `archive\opsdesk-tickets-2026-12-13.csv`），详见 [opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)。本文件描述的 `HighPriorityOpenTickets`（读 `samples\powerplatform\tickets.xlsx`）保留作 Week14 Excel 能力历史证据，下表与截图均为当时的 8 列样例输出；当前仓库 `high-priority-open-2026-12-13.csv` 已被 Week21 实时流覆盖为 10 列（前 8 列同名兼容）。

- 完成日期：2026-12-16
- 桌面流名称：`HighPriorityOpenTickets`（9 个动作）
- 输入：`samples/powerplatform/tickets.xlsx`（Sheet `Tickets`，表头 8 列）
- 输出：`high-priority-open-2026-12-13.csv`（UTF-8，8 列含表头，3 行）
- 归档：`archive/tickets-2026-12-13.xlsx`
- 截图：`docs/images/pad-excel-high-open.png`、`docs/images/pad-excel-high-open-message.png`

## 业务规则

- 筛选：`priority = High` **且** `status <> Closed`；
- 当前数据预期：`#1 空压机异响`、`#5 冷却塔水泵渗漏`、`#7 配电柜温度偏高`（`#3` 为 High 但 Closed，排除）。

## 实际动作（中文 PAD UI）

1. `启动 Excel`：并打开以下文档 `D:\work\dotnet-m365-learning\samples\powerplatform\tickets.xlsx`；生成实例 `ExcelInstance`。
2. `从 Excel 工作表中读取`：检索 `工作表的所有可用值`；`高级 → 区域的第一行包含列名 = 开`；输出 `ExcelData`。
3. `关闭 Excel`：实例 `%ExcelInstance%`；`不保存文档`。
4. `筛选数据表`：`%ExcelData%`，`[priority] = 'High'` → `FilteredDataTable`（4 行）。
5. `筛选数据表`：`%FilteredDataTable%`，`[status] <> 'Closed'` → `FilteredDataTable2`（3 行）。
6. `写入 CSV 文件`：`%FilteredDataTable2%` → `...\high-priority-open-2026-12-13.csv`；UTF-8；`高级 → 包含列名 = 开`。
7. `复制文件`：源 `tickets.xlsx` → 目标文件夹 `...\archive`；文件存在 `覆盖`。
8. `重命名文件`：`...\archive\tickets.xlsx` → 新名称 `tickets-2026-12-13`；保留扩展名 `开`；文件存在 `覆盖`。
9. `显示消息`：标题 `高优先级未闭环`；正文 `高优先级未闭环 %FilteredDataTable2.RowsCount% 条`。

## 关键设置/踩坑

- **Excel 读取默认不把第一行当表头**：`区域的第一行包含列名` 必须打开；否则 `ExcelData` 为 9 行 0 列，筛选报 `列名称 'priority' 不存在`。
- **CSV 写入默认不带表头**：`包含列名` 必须打开；否则只有 3 行数据。
- `复制文件` 不改名；需要再补 `重命名文件`，才能得到 `tickets-2026-12-13.xlsx`。
- 关闭 Excel 选“不保存文档”；源文件不被修改。

## 运行结果

```csv
ticketId,title,device,status,priority,createdAt,closedAt,closedBy
1,空压机异响,EQ-001,Open,High,2026-12-12T22:55:15Z,,
5,冷却塔水泵渗漏,EQ-021,Open,High,2026-12-13T05:30:00Z,,
7,配电柜温度偏高,EQ-040,Open,High,2026-12-13T08:45:00Z,,
```

运行变量：`ExcelData` 8×8、`FilteredDataTable` 4×8、`FilteredDataTable2` 3×8；消息框显示“高优先级未闭环 3 条”。

## 与日报流对比

| | 第 13 周日报流 | 第 14 周 Excel 流 |
|---|---|---|
| 输入 | CSV | Excel `.xlsx` |
| 处理 | 6 个筛选 + 6 个计数 + For each/2 个 Switch | 2 个筛选 + 写 CSV + 归档/重命名 |
| 输出 | Markdown 日报 | CSV 高优先级未闭环清单 |
| 关键动作 | 计数/覆盖/追加/Switch | Excel 启动/读取/关闭、筛选、写 CSV、复制、重命名 |

## 与本地原型 API 对账

`scripts/verify-pad-high-open.ps1` 读取本流输出 CSV 的 `ticketId` 列，调用本地 Dataverse 原型（`http://localhost:18090`）的
`GET /api/tickets?priority=High` 并过滤未闭环，期望两端一致为 `#1/#5/#7`：

```powershell
dotnet run --project src/OpsDesk.Api --launch-profile http   # 终端 1
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-high-open.ps1
```

## 已知限制

- 日期 `2026-12-13` 及输出文件名目前硬编码；要每天跑需改成变量/表达式（例如 `formatDateTime(utcNow(),'yyyy-MM-dd')`）。
- 保留源表全部 8 列；若只要 6 列，可再加“保留列/删除列”动作。
- `archive` 目录需事先存在；若要换机器，建议加 `如果文件夹不存在则创建` 动作。
- 本地流不连接云；不使用任何 M365 租户。
