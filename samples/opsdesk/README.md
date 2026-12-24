# OpsDesk 导出样例

| 文件 | 数据档 | 说明 |
| --- | --- | --- |
| `opsdesk-tickets-rich-24.csv` | **rich**（8 个多角色账号 + 24 条工单） | `run-local-demo.ps1 -RichDemo` / `start-opsdesk-demo.cmd` 的实时导出快照：10 列固定表头、UTF-8 BOM、24 行。用于 UI/多角色演示、与其他文档对照；**不用于 PAD 对账**。 |

## base 档在哪里？

PAD 两条桌面流、`scripts/verify-pad-live.ps1`、`daily-report-2026-12-13.md`、`high-priority-open-2026-12-13.csv`、`archive/opsdesk-tickets-2026-12-13.csv` 以及旧样例 `samples/powerplatform/tickets.csv` / `tickets.xlsx` 都保持 **base 档 8 条**不变（`#1–#8`，High 未闭环 `#1/#5/#7`）。这是 Week21 定下的 PAD 契约，不要用 rich 的 24 条替换。

## 重新生成

```powershell
# rich 导出样例（24 行）
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -RichDemo
# 导出文件：exports\opsdesk-tickets.csv（24 行 / 10 列 / UTF-8 BOM）

# base 导出（PAD 对账用，8 行）
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1
# 随后在 Power Automate Desktop 手动运行两条流，再运行
powershell -ExecutionPolicy Bypass -File scripts\verify-pad-live.ps1
```

> 两者共用同一个 `exports\opsdesk-tickets.csv` 路径；不要刚跑完 rich 就运行 PAD 流/`verify-pad-live.ps1`，先跑默认 base 脚本恢复 8 条导出。rich 样例复制命令：`Copy-Item exports\opsdesk-tickets.csv samples\opsdesk\opsdesk-tickets-rich-24.csv`。
