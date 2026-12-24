# OpsDesk ↔ PAD 实时导出闭环（Week21）

- 日期：2026-12-16
- 范围：OpsDesk 实时导出 → `exports\opsdesk-tickets.csv` → Power Automate Desktop 两条流 → 日报 + 高优先级清单 + 归档 → `verify-pad-live.ps1` 验收
- 关联：[business-analysis.md](business-analysis.md) §6.1（字段映射）、[dataverse-prototype.md](dataverse-prototype.md) §6.1（导出契约）、[pad-excel-flow.md](pad-excel-flow.md)（Week14 Excel v1 历史流）
- 边界：无 M365 租户；PAD 仍是本机桌面 GUI 流，由人在 Power Automate 控制台手动运行，不放入 CI，也不由脚本自动触发。
- **base 档约束（Week24 补充）**：本文所有数字（导出 8 行、日报 6/2/2/2/3/5 + 6 行、高优先级 1,5,7、归档）均基于 **base 档 8 条**种子。`run-local-demo.ps1 -RichDemo` 会导出 24 行，不适用于 PAD 对账与 `verify-pad-live.ps1` 校验；做 PAD 端到端演示前请使用默认的 base 模式（重新生成全新 DB 与导出）。

## 1. 数据流

```text
PowerShell: scripts/run-local-demo.ps1（默认 base 档：全新临时 DB + 8 条种子 + 临时 JWT 密钥）
  → STEP 4/5: PAD CSV ↔ API 高优先级未闭环对账（1,5,7）
  → STEP 5/5: admin 登录 JWT → GET /api/exports/tickets.csv
      → exports\opsdesk-tickets.csv（UTF-8 BOM，10 列，8 行；exports/ 已忽略不入库）
  → [手动] Power Automate Desktop：TicketDailyReport（读 exports\opsdesk-tickets.csv）
      → daily-report-2026-12-13.md（6 / 2 / 2 / 2 / 3 / 5 + 6 行明细）
  → [手动] Power Automate Desktop：HighPriorityOpenTickets_Live（读同一导出 CSV）
      → high-priority-open-2026-12-13.csv（10 列，3 行：1,5,7）
      → archive\opsdesk-tickets-2026-12-13.csv（归档源文件）
  → PowerShell: scripts/verify-pad-live.ps1
      → PASS / FAIL（导出 10 列/8 行；日报 6/2/2/2/3/5 + 6 行；高优 10 列/3 行 1,5,7；归档存在）
```

> **可复现前提**：以上数字对应 `run-local-demo.ps1` 新建的空库种子（8 条工单，固定日期 2026-12-13）。如果先在 `/demo.html` 工作台审批/关闭/创建工单，导出内容会变化，PAD 日报与高优先级输出也会变化；做端到端演示前请重新运行 `run-local-demo.ps1` 获取全新 DB 与导出文件。

## 2. 命令与步骤

### 2.1 第一步：一键启动 + 实时导出（`run-local-demo.ps1`）

```powershell
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1
# 可选：-KeepRunning 导出后保留 API，便于同时打开工作台演示
powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning
```

脚本 5 步：构建 `OpsDesk.Api` → 空库迁移启动 → `/health` + `/demo.html` 200 → JWT 登录后 PAD CSV↔API 对账 PASS（`1,5,7`）→ admin 登录导出 `exports\opsdesk-tickets.csv`（`rows=8, cols=10, bom=true`）。默认导出后即停止 API（PAD 只读文件，不需要 API 在线）；`-KeepRunning` 保留 API。

单独导出（API 已运行时）：

```powershell
powershell -ExecutionPolicy Bypass -File scripts/export-opsdesk-tickets.ps1
# 可选参数：-ApiBase / -Username / -Password / -OutputCsv / -ExpectedRows / -KeepExisting
powershell -ExecutionPolicy Bypass -File scripts/export-opsdesk-tickets.ps1 -ApiBase http://127.0.0.1:18090 -KeepExisting
```

- 登录 token 只保存在内存中，不落盘、不打印；导出文件覆盖写入 `exports\opsdesk-tickets.csv`（保留 UTF-8 BOM）。
- 脚本校验：表头必须为 10 列固定契约、数据行数默认 8（全新种子）；不匹配时 `FAIL:` + 非零退出码。
- API 未启动时提示先运行 `run-local-demo.ps1 -KeepRunning`；密码错误提示 401。

### 2.2 第二步：在 Power Automate Desktop 手动运行两条流

1. 打开 Power Automate 控制台（本机桌面流），确认**没有断点**；
2. 运行 `TicketDailyReport`：第 1 个「从 CSV 文件读取」已改为 `D:\work\dotnet-m365-learning\exports\opsdesk-tickets.csv`（原 `samples\powerplatform\tickets.csv` 保留作样例）；其余筛选/计数/写明细/两个 Switch 不变；导出多出的 `department`、`approvalRequired` 两列按列名筛选不受影响；
   - 期望：`daily-report-2026-12-13.md` 为 `当日新建工单 6 / 状态分布 待处理 2 / 处理中 2 / 已关闭 2 / 当日关闭 3 / 未闭环 5` + 6 行明细（#2/#4/#5/#6/#7/#8）；
   - 截图：`docs/images/opsdesk-pad-daily-live.png`；
3. 运行 `HighPriorityOpenTickets_Live`（Week21 新建的 CSV 版，旧 Excel 流保留为 v1）：
   - 动作链：从 CSV 文件读取 `exports\opsdesk-tickets.csv` → 筛选 `priority = High` → 筛选 `status <> Closed` → 写入 CSV `high-priority-open-2026-12-13.csv`（UTF-8 + 包含列名）→ 复制 `exports\opsdesk-tickets.csv` 到 `archive` → 重命名 `archive\opsdesk-tickets.csv` 为 `opsdesk-tickets-2026-12-13`（保留扩展名）→ 显示消息 `高优先级未闭环 3 条`（以实际界面动作为准）；
   - 期望：`high-priority-open-2026-12-13.csv` 表头 10 列 + 3 行（`1,5,7`），归档 `archive\opsdesk-tickets-2026-12-13.csv`；
   - 截图：`docs/images/opsdesk-pad-high-live.png`。

### 2.3 第三步：自动校验（`verify-pad-live.ps1`）

```powershell
powershell -ExecutionPolicy Bypass -File scripts/verify-pad-live.ps1
# 可选参数：-ExportCsv / -DailyReport / -HighPriorityCsv / -ArchiveCsv / -ReportDate / -ExpectedOpenHighIds
```

校验项与输出：

```text
PASS: export CSV: 10 columns / 8 rows (D:\work\dotnet-m365-learning\exports\opsdesk-tickets.csv)
PASS: daily report: 6/2/2/2/3/5 + 6 detail rows (2,4,5,6,7,8)
PASS: high priority CSV: 10 columns / 3 rows / ticketIds 1,5,7
PASS: archive: opsdesk-tickets-2026-12-13.csv exists (10 columns / 8 rows)
PAD_LIVE: PASS
```

任意一项不满足输出 `FAIL:` 并返回退出码 1。

## 3. 文件对应关系（v1 Excel 流 vs v2 实时 CSV 流）

| 项 | v1（Week14，保留作历史证据） | v2（Week21，最终演示主流程） |
| --- | --- | --- |
| 高优先级流 | `HighPriorityOpenTickets`（读 `samples\powerplatform\tickets.xlsx`） | `HighPriorityOpenTickets_Live`（读 `exports\opsdesk-tickets.csv`） |
| 输入来源 | 静态 Excel 样例 | OpsDesk 实时导出（Admin JWT → `GET /api/exports/tickets.csv`） |
| 输出 CSV | `high-priority-open-2026-12-13.csv`（当时 8 列） | `high-priority-open-2026-12-13.csv`（10 列，前 8 列同名兼容） |
| 归档 | `archive\tickets-2026-12-13.xlsx` | `archive\opsdesk-tickets-2026-12-13.csv` |
| 日报流 | `TicketDailyReport` 读 `samples\powerplatform\tickets.csv` | `TicketDailyReport` 同流改路径读 `exports\opsdesk-tickets.csv` |

- 旧样例 `samples\powerplatform\tickets.csv` / `tickets.xlsx` 不覆盖；旧 Excel 流不删除。
- 当前仓库内 `high-priority-open-2026-12-13.csv` 与 `daily-report-2026-12-13.md` 为 Week21 实时流产出（`archive\opsdesk-tickets-2026-12-13.csv` 为实时归档）；`exports/` 是生成物已在 `.gitignore` 忽略。

## 4. 校验证据（2026-12-16）

- 一键脚本（默认模式，退出码 0）：`STEP 1/5`～`STEP 5/5` 完成，`RECONCILE: PASS`、`EXPORT: D:\work\dotnet-m365-learning\exports\opsdesk-tickets.csv (rows=8, cols=10, bytes=823, bom=true)`、`EXPORT_OK`、`EXPORT: PASS`、`CLEANUP` 正常；随后 `verify-pad-live.ps1` 输出 `PAD_LIVE: PASS`。
- PAD 运行截图：`docs/images/opsdesk-pad-daily-live.png`（日报流读实时导出并运行成功）、`docs/images/opsdesk-pad-high-live.png`（高优先级 CSV 流运行成功）。
- 回归：`tests/OpsDesk.Tests` **95/95**、全解决方案 **211/211** 保持；CI 三个 job 绿；CI 不运行 PAD GUI（仅运行离线测试与 `PadCsvConsistencyTests` 读取输出 CSV 对账）。

## 5. 已知限制

- **PAD 是桌面 GUI 流**：两条流由人工在 Power Automate 控制台运行；`run-local-demo.ps1` 只负责起 API、对账与导出，不触发 PAD，不伪装成“一条命令全自动”；`verify-pad-live.ps1` 自动验收输出文件。
- **日期/文件名硬编码**：PAD 流中 `ReportDate=2026-12-13` 与输出文件名固定；每天运行需改为变量/表达式。
- **全量导出**：`GET /api/exports/tickets.csv` 在 base 档导出全部 8 条种子工单（rich 档为 24 条，不用于本 PAD 链路），日期/状态过滤在 PAD 内完成（导出接口本身支持 `status`/`priority`/`department` 参数，可按需扩展脚本参数）。
- **数据可复现性**：仅在全新 DB/种子下保证 6/3/5 与 1,5,7；在工作台修改过工单后需重新运行 `run-local-demo.ps1`。
- **归档目录**：`archive` 需存在；PAD 复制+重命名遇到同名文件按流设置覆盖。
- **不进 CI / 无租户**：PAD GUI 与本地 `exports/` 不进入 CI；整个链路不依赖 M365/Power Platform 云环境。
