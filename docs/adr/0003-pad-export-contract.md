# ADR-0003：PAD 导出契约——API 产出固定 10 列 CSV，桌面流手动运行

- 状态：Accepted
- 日期：2026-12-17
- 决策人：项目作者
- 相关文档：[architecture.md](../architecture.md)、[opsdesk-pad-e2e.md](../opsdesk-pad-e2e.md)、[business-analysis.md](../business-analysis.md)、[dataverse-prototype.md](../dataverse-prototype.md)

## 背景（Context）

设备科每天需要两类自动化产物：日报（当日新建/状态分布/关闭/未闭环/明细）与高优先级未闭环清单（含归档）。项目最初在 Power Automate Desktop（PAD）用 Excel/CSV 样例跑通；Week21 起要让 PAD 读 OpsDesk 的实时数据，同时保持无租户可演示、可验收。

约束：

- PAD 是 Windows 桌面 GUI 流，适合与 Excel/文件交互，不适合作复杂 HTTP + JWT 客户端；
- 面试环境需要数字确定性（全新种子库 → 可复现输出）与自动验收；
- 不允许伪造 PAD 自动运行，也不把桌面 GUI 放进 CI。

## 决策（Decision）

1. **由 API 导出 CSV，而非让 PAD 直连数据库/调用多个 API**：
   - 端点：`GET /api/exports/tickets.csv`，仅 Admin（Employee/Engineer 403 `forbidden`，无 token 401 `unauthorized` + `WWW-Authenticate: Bearer`）。
   - 支持 `status` / `priority` / `department` 查询过滤；默认导出全部可见工单（种子 8 行）。
2. **固定导出契约**：
   - 响应 `Content-Type: text/csv; charset=utf-8`，UTF-8 BOM（`EF BB BF`），CRLF 兼容读取；
   - 固定 10 列表头（顺序不可变）：`ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired`；
   - `Content-Disposition: attachment; filename="opsdesk-tickets-<yyyyMMdd>.csv"`；
   - 字段与 KPI/PAD 列映射见 [business-analysis.md](../business-analysis.md) §6.1；含逗号/引号标题按 RFC 4180 转义且列数保持 10。
3. **文件中转**：`scripts/export-opsdesk-tickets.ps1` admin 登录拿 JWT → 调导出端点 → 保存 `exports\opsdesk-tickets.csv`（校验表头/行数，不落密钥）；`run-local-demo.ps1` 的 STEP 6/6 自动执行导出。`exports/` 已 gitignore。
4. **PAD 两条实时流读同一导出**：
   - `TicketDailyReport`：读 `exports\opsdesk-tickets.csv`，输出 `daily-report-2026-12-13.md`（6/2/2/2/3/5 + 6 行明细 #2/#4/#5/#6/#7/#8）；
   - `HighPriorityOpenTickets_Live`：读同一导出，筛 `priority = High` 且 `status <> Closed`，输出 `high-priority-open-2026-12-13.csv`（10 列/3 行 `1,5,7`）并归档源文件到 `archive\opsdesk-tickets-2026-12-13.csv`；
   - 旧 Excel 流 `HighPriorityOpenTickets`（v1）保留为历史证据。
5. **自动验收**：`scripts/verify-pad-live.ps1` 校验导出（10 列/8 行）、日报（日期/6 行明细/计数）、高优先级（10 列/3 行/IDs 1,5,7）、归档存在，输出 `PAD_LIVE: PASS`；`PadCsvConsistencyTests` 在 `dotnet test`/CI 中校验 PAD 输出 CSV 与 API 结果一致。
6. **手动运行边界**：PAD 桌面流由人在 Power Automate Desktop 运行，脚本与 CI 绝不自动触发；CI 只验证 API 导出契约与离线一致性测试。

## 备选方案与代价（Alternatives）

| 备选 | 内容 | 为什么不选 / 代价 |
| --- | --- | --- |
| A. PAD 直接调 HTTP API | 在 PAD 里取 token + 调 `/api/tickets` + 解析 JSON | PAD 处理 JWT/JSON 与分页繁琐、调试困难、演示易碎；导出契约也更难被测试钉住 |
| B. 单独的定时导出服务/后台任务 | 后台定时写 CSV 或推送邮件 | 无租户/无调度基础设施，多一个进程与失败恢复面；演示数据确定性变差 |
| C. 直接导出 Excel（.xlsx） | API 生成 xlsx 供 PAD 读取 | 额外依赖且二进制契约难测试；CSV 兼容 PAD/Excel/Python 校验且便于 diff |
| D. 把 PAD 流放进 CI | 自动跑桌面流 | PAD 是 Windows GUI 桌面流，CI 无法可靠运行；违背“不假装一键自动”的诚实边界 |
| E. 屏幕/脚本模拟 PAD 输出 | 用脚本直接生成日报而不跑 PAD | 属于伪造证据；保留真实 PAD 运行截图 + 手动步骤 + 自动校验，边界清晰 |

## 后果（Consequences）

### 正面

- 导出是稳定、可测、可读的窄契约：8 个 `ExportTests` + `PadCsvConsistencyTests` + 新版前端报表页导出 + E2E 校验（BOM、10 列、8 行、文件名）共同钉住。
- PAD 流只做“读文件 + 筛选/聚合 + 写文件/归档”，演示稳定且可在无租户环境复现。
- 业务与自动化解耦：未来若换 BI/脚本消费者，读取同一 CSV 即可；导出过滤参数可被 API 调用方复用。
- 诚实边界：PAD 桌面流手动运行、脚本只负责准备与校验，不伪装自动触发。

### 成本与代价

- **日期/文件名硬编码**：PAD 流与输出名固定 `2026-12-13`，每天运行需手动改为变量。
- **手动步骤**：每次演示需要人工在 PAD 控制台运行两条流后再执行校验脚本。
- **数据快照**：工作台审批/关闭/新建后导出会变化，PAD 输出随之变化；做端到端演示前需重跑 `run-local-demo.ps1` 获取全新种子库。
- **仅 Admin 导出**：Engineer 本部门导出未开放；如需要可后续扩展范围与过滤。

### 后续行动

1. 若进入真实运行：把日期/输出路径参数化（PAD 变量或命令行参数），并评估定时触发与失败告警。
2. 保持契约兼容：新增列只能追加在末尾并同步更新 `verify-pad-live.ps1`、`PadCsvConsistencyTests` 与业务分析 §6.1。
3. 不把 PAD 桌面 GUI 搬进 CI；CI 继续覆盖 API 导出契约与 PAD 输出一致性测试。
