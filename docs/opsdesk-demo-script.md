# OpsDesk 演示脚本与视频分镜（v1.1 · 3–5 分钟）

- 日期：2026-12-24（v1.1 多角色/丰富演示档版；替代 2026-12-17 的 base 版视频）
- 视频文件：[docs/demo/opsdesk-demo.mp4](demo/opsdesk-demo.mp4)（1280×720，**4 分 29 秒**，25 fps，H.264 + AAC，约 9.2 MB，中文旁白 + 画面字幕）
- 封面：[docs/images/opsdesk-demo-cover.png](images/opsdesk-demo-cover.png)
- 数据档：**rich 档**（8 个多角色/多部门账号 + 24 条工单）；PAD 段落使用 **base 档 8 条基线**的真实运行截图，两者在视频里明确区分。
- 前端截图：`docs/images/opsdesk-web-*.png` 已同步为 rich 档（8 账号登录、24 条列表/报表、engineer2/employee2 视角等）；PAD 输出/样例保持 base 档不变。
- 关联：[README](../README.md)、[architecture.md](architecture.md)、[opsdesk-web.md](opsdesk-web.md)、[opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)、[business-analysis.md](business-analysis.md)

## 1. 录制说明（真实性与边界）

- **数据是真实的**：整段视频使用 `OpsDesk.Api` 的 rich 种子档（8 个演示账号 + 24 条工单），在 Production 环境 + 显式本地演示开关（`Seed__DemoUsers=true`、`Seed__DemoProfile=rich`、`OpenApi__Enabled=true`）+ 全新临时 SQLite 库上运行。没有假数据页面，也没有云上伪造画面。
- **浏览器画面来源**：由 Playwright 驱动本机 Edge 访问真实启动的 API 与 `/app/`，边操作边录制 1280×720 视频（登录页 → admin2 仪表盘 → 列表筛选 → #14 的 409 → 审批/关闭/重开 → engineer2/employee2 角色切换 → 报表导出 24 行）。`admin2`、`engineer2`、`employee2`、`admin` 均为真实登录流程。
- **字幕与旁白**：底部中文字幕为清晰可读的叠层；旁白由 Windows 中文 TTS（Microsoft Huihui Desktop）合成。字幕会按场景压住页面底部一小条，不改变业务数据与流程。没有展示任何 JWT 密钥或完整 token。
- **录制专用 toast 开关**：无头 Edge 在 Fluent Toast 门户打开时，视频合成帧会偶发空白。采集时通过 `window.__OPSDESK_CAPTURE__ = true` 关闭瞬时 toast，保证画面连续；正常使用与 E2E 不设置该标记，toast 行为不变（见 `apps/opsdesk-web/src/toast.tsx` 注释）。
- **PAD 段落**：PAD 是 Windows 桌面 GUI 流，必须由人手动运行；视频使用 Week21 的真实 PAD 运行截图（`opsdesk-pad-daily-live.png`、`opsdesk-pad-high-live.png`），并说明日报/高优先级/归档校验对应 **base 档 8 条**基线；rich 档 24 条不用于 `verify-pad-live.ps1`。PAD 自动运行不会被伪造。
- **Docker 段落**：本机没有 Docker CLI，未录 Docker 启动画面；容器构建/健康/数据卷/`/app/` 冒烟由 CI `OpsDesk Docker Build / Smoke` 验证，视频与文档均明确标注。
- **数字口径**：OpsDesk **108/108**、全解决方案 **224/224**、浏览器 E2E **30 checks**、CI **5 个 job**；rich 档 24 条（Open 10 / InProgress 6 / Closed 8；High 12 / Medium 7 / Low 5；Facility 9 / Production 10 / Logistics 5；审批 Pending 6 / Approved 4 / Rejected 1）；base 档 8 条（High 未闭环 3：`#1/#5/#7`；待审批 3；已关闭 3）。
- **制作方式**：幻灯片由 HTML 渲染；浏览器段由 Playwright 录制真实页面；ffmpeg 做 1280×720/25 fps 归一、字幕叠层、TTS 对齐与 H.264/AAC 合成。产物入库，临时管线不提交。

## 2. 分镜表（与视频时间点对应）

| 时间 | 场景 | 画面 / 操作 | 旁白 | 字幕/关键信息 |
| --- | --- | --- | --- | --- |
| 0:00–0:24 | S01 业务问题与闭环 | 标题页：设备维修靠电话/Excel 的痛点 + OpsDesk 闭环 + 真实 admin2 仪表盘；展示 8 账号/3 部门/24 工单 | 设备维修如果还在靠电话和 Excel，报修容易漏，审批没有记录，日报还要靠手工统计。OpsDesk 是一个本地优先的设备维保工单闭环平台，把报修、派单、审批、关闭、重开和报表串成一条可审计的流程。 | 报修→派单→处理→High 审批↔关闭→重开；服务端规则、JWT/RBAC、409 子错误码 |
| 0:24–0:47 | S02 v1.1 丰富演示档 | 角色卡：Admin×2 / Engineer×3 / Employee×3；24 条、待审批 6、High 未闭环 8、已关闭 8 | 这次我们使用 v1.1 的丰富演示档：八个演示账号，包括两个管理员、三个工程师和三个员工，覆盖 Facility、Production、Logistics 三个部门；一共二十四条工单，包含不同的状态、优先级和审批记录。 | 8 个演示账号 · 3 个部门 · 24 条工单；Pending 6 / Approved 4 / Rejected 1 |
| 0:47–1:06 | S03 登录页（真实采集） | 打开 `/app/`：8 个账号两列一键填入；点击 `admin2`、`admin` 填入表单 | 先看登录页。八个本地演示账号做成了两列一键填入，可以快速切换不同角色；所有业务接口都需要 JWT 认证，而生产环境默认不会写入这些演示账号。 | 8 个演示账号：2 Admin / 3 Engineer / 3 Employee，覆盖 3 个部门 |
| 1:06–1:26 | S04 admin2 仪表盘（真实采集） | admin2 登录：KPI 8 / 6 / 24 / 8；状态/优先级分布；待审批队列；近期工单 | 用 Production 管理员 admin2 登录。仪表盘显示 High 加未闭环八条、待审批六条、当前可见二十四条、已关闭八条；下面还有状态和优先级分布、待审批队列和近期工单。 | admin2 仪表盘：High 未闭环 8 · 待审批 6 · 可见 24 · 已关闭 8 |
| 1:26–1:42 | S05 工单列表与筛选（真实采集） | 工单列表 24 条；优先级筛选 High → 12 条 → 恢复全部 | 工单列表支持关键字、状态、优先级、部门和排序；管理员能看到二十四条，工程师和员工则只能看到服务端按部门和创建人过滤后的范围。 | 工单列表：关键字/状态/优先级/部门/排序；服务端按角色与部门限定可见范围 |
| 1:42–2:05 | S06 #14 详情 + 409（真实采集） | 搜索“冲压机”→ #14 冲压机液压油温高（High / InProgress / Pending）→ 点击关闭 → 确认 → 409 `approval_pending` 可读错误 | 打开十四号工单，冲压机液压油温高。它是高优先级工单，最新审批还是待审批，直接关闭会被服务端以四百零九拦截，并返回 approval pending；前端把错误翻译成可读提示，同时保留状态码和子错误码。 | #14 直接关闭 → 409 approval_pending：中文可读提示 + 状态码 + 子错误码 |
| 2:05–2:31 | S07 审批 → 关闭 → 重开（真实采集） | 审批通过（填写意见“现场复核：油温回落可控，同意关闭后复查”）→ 关闭 → 重开 → 新 Pending（版本 v4） | 现在管理员填写意见并审批通过，工单就可以关闭了。接着把它重开：高优先级工单会自动创建一条新的待审批记录，必须重新审批之后才能再次关闭。这里所有业务规则都在服务端执行，前端只负责呈现和提示。 | 审批通过 → 关闭 → 重开：High 工单自动新建 Pending，重新审批后才能再次关闭 |
| 2:31–2:54 | S08 多角色切换（真实采集） | engineer2 登录：Production 未闭环 7 条、只读操作；退出 → employee2 登录：自己的 5 条、无审批队列（列表 5 条） | 再切换两个角色。Production 工程师 engineer2 登录后，只看到本部门未闭环的七条工单，审批和关闭按钮是只读的；Logistics 员工 employee2 登录后，只看到自己创建的五条工单，导航里没有审批队列，也不能导出。 | engineer2 只见 Production 未闭环 7 条；employee2 只见自己的 5 条且无审批队列 |
| 2:54–3:19 | S09 报表与导出（真实采集） | 导出与报表：High+未闭环 8 条；导出 CSV（真实下载 24 行 / 10 列 / BOM）；提示 PAD 用 base 8 条基线 | 回到管理员，打开导出与报表：高优先级且未闭环展示八条；导出的 CSV 固定十列、带 UTF-8 BOM，这次包含二十四行。和 PAD 使用的是同一份字段契约，但 PAD 的日报和高优先级对账仍然使用基础档的八条工单。 | rich 档导出 10 列 / UTF-8 BOM / 24 行；PAD 对账固定使用 base 档 8 条基线 |
| 3:19–3:42 | S10 PAD 实时闭环 | 两张真实 PAD 运行截图 + 三步流程：导出 → 两条桌面流 → `verify-pad-live.ps1` | Power Automate Desktop 仍然是桌面手动运行。日报流读取实时导出，输出当日新建六条；高优先级流筛选高优先级未闭环的三条并归档；verify PAD live 脚本自动校验这些产物。这里展示的是基础档八条基线。 | base 8 条：TicketDailyReport 6/2/2/2/3/5 + 6 行；HighPriorityOpenTickets_Live 3 行（#1/#5/#7）+ 归档；PAD_LIVE: PASS |
| 3:42–4:07 | S11 工程化与安全 | 数字卡 108 / 224 / 30 / 5；JWT、限流、安全默认值、Docker、事务边界 | 工程化方面，OpsDesk 有一百零八个 OpsDesk 测试、全方案二百二十四个测试、三十项浏览器 E2E 和五个 CI job，包括前端构建和 Docker 冒烟；容器以非 root 运行，带健康检查和数据卷，生产默认关闭演示种子和 OpenAPI。 | 108 OpsDesk / 224 全方案 / 30 E2E / 5 CI；PBKDF2+JWT+RBAC；Production 默认关种子/OpenAPI；Docker 非 root/healthcheck/数据卷 |
| 4:07–4:29 | S12 边界与收尾 | 左右对照：当前边界 vs 拿到租户后的下一步；仓库地址 | 最后说清楚边界：没有真实租户，M365 和 Teams 只做了本地预研，不伪造云上结果；本机没有 Docker，容器由 CI 验证。下一步如果拿到租户，可以接 Entra、Teams 和 Graph。谢谢观看。 | 无租户 / M365 仅本地预研 / Docker 由 CI 验证 / SQLite、JWT、限流边界 |

> 时间点对应成片 269.38 秒（末尾留 0.1–0.2 秒帧取整差）；各段以旁白 + 1.0 秒留白拼接。

## 3. 完整旁白稿

```text
S01 设备维修如果还在靠电话和 Excel，报修容易漏，审批没有记录，日报还要靠手工统计。OpsDesk 是一个本地优先的设备维保工单闭环平台，把报修、派单、审批、关闭、重开和报表串成一条可审计的流程。

S02 这次我们使用 v1.1 的丰富演示档：八个演示账号，包括两个管理员、三个工程师和三个员工，覆盖 Facility、Production、Logistics 三个部门；一共二十四条工单，包含不同的状态、优先级和审批记录。

S03 先看登录页。八个本地演示账号做成了两列一键填入，可以快速切换不同角色；所有业务接口都需要 JWT 认证，而生产环境默认不会写入这些演示账号。

S04 用 Production 管理员 admin2 登录。仪表盘显示 High 加未闭环八条、待审批六条、当前可见二十四条、已关闭八条；下面还有状态和优先级分布、待审批队列和近期工单。

S05 工单列表支持关键字、状态、优先级、部门和排序；管理员能看到二十四条，工程师和员工则只能看到服务端按部门和创建人过滤后的范围。

S06 打开十四号工单，冲压机液压油温高。它是高优先级工单，最新审批还是待审批，直接关闭会被服务端以四百零九拦截，并返回 approval pending；前端把错误翻译成可读提示，同时保留状态码和子错误码。

S07 现在管理员填写意见并审批通过，工单就可以关闭了。接着把它重开：高优先级工单会自动创建一条新的待审批记录，必须重新审批之后才能再次关闭。这里所有业务规则都在服务端执行，前端只负责呈现和提示。

S08 再切换两个角色。Production 工程师 engineer2 登录后，只看到本部门未闭环的七条工单，审批和关闭按钮是只读的；Logistics 员工 employee2 登录后，只看到自己创建的五条工单，导航里没有审批队列，也不能导出。

S09 回到管理员，打开导出与报表：高优先级且未闭环展示八条；导出的 CSV 固定十列、带 UTF-8 BOM，这次包含二十四行。和 PAD 使用的是同一份字段契约，但 PAD 的日报和高优先级对账仍然使用基础档的八条工单。

S10 Power Automate Desktop 仍然是桌面手动运行。日报流读取实时导出，输出当日新建六条；高优先级流筛选高优先级未闭环的三条并归档；verify PAD live 脚本自动校验这些产物。这里展示的是基础档八条基线。

S11 工程化方面，OpsDesk 有一百零八个 OpsDesk 测试、全方案二百二十四个测试、三十项浏览器 E2E 和五个 CI job，包括前端构建和 Docker 冒烟；容器以非 root 运行，带健康检查和数据卷，生产默认关闭演示种子和 OpenAPI。

S12 最后说清楚边界：没有真实租户，M365 和 Teams 只做了本地预研，不伪造云上结果；本机没有 Docker，容器由 CI 验证。下一步如果拿到租户，可以接 Entra、Teams 和 Graph。谢谢观看。
```

## 4. 录制前检查清单（复现/重录）

1. **干净数据 + rich 档**：
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -RichDemo -KeepRunning
   # 或双击 start-opsdesk-demo.cmd（默认 -Fresh -RichDemo）
   # 确认 8 账号 / 24 条 / 待审批 6 / High 未闭环 8
   ```
2. **截图**：当前 `docs/images/opsdesk-web-*.png` 为 rich 档（15 张）：登录 8 账号、仪表盘、列表、#14 详情/409/关闭/重开、#20 已驳回、报表导出 24 行、审批队列 6 条、engineer2/employee2/employee2 列表、两张 390px 移动端。PAD 截图与输出保持 base 8 条。
3. **数字核对**：OpsDesk **108** / 全方案 **224** / E2E 30 / CI 5 job / rich 24 条 / base 8 条（PAD：6/2/2/2/3/5 + 6 行，High 1,5,7）。
4. **录屏/采集**：
   - `apps/opsdesk-web/e2e/` 中的 Playwright 采集脚本会调用真实 API；视频采集时需要 `window.__OPSDESK_CAPTURE__ = true` 关闭瞬时 toast（避免无头 Edge 合成帧空白），并设置 1280×720、25 fps；
   - 幻灯片为 1280×720；旁白用 Windows `System.Speech` Huihui，逐场景生成 WAV；ffmpeg 统一 1280×720/25fps、叠字幕、混音、H.264/AAC 合成；
   - 如果使用 OBS/Game Bar 人工录屏，可直接按第 2 节分镜；但务必避免录到密钥/token，并保持 rich/base 数据口径一致。
5. **PAD**：录制/截图前确认 `docs/images/opsdesk-pad-daily-live.png`、`opsdesk-pad-high-live.png` 为当前真实截图；跑 `verify-pad-live.ps1` 输出 `PAD_LIVE: PASS`；PAD 人工运行，不放入自动录屏。
6. **发布检查**：核对 README 视频链接/封面/时长（4:29）/体积（约 9.2 MB）、字幕与旁白一致、无敏感画面；`git status` 干净（产物视频与图片需入 git；`exports/`、`wwwroot/app/` 不入库）。

## 5. 常见问题

- **为什么视频是 v1.1 rich 档，而 PAD 还是 base 8 条？** rich 档是为多角色/多部门 UI 演示新增的；PAD 两条桌面流、样例 CSV、`verify-pad-live.ps1` 从 Week21 起就锁定 base 8 条契约。两者通过"是否 `-RichDemo` / 是否导出到 `exports`"显式分开；视频在 S09/S10 也说明了这一点。做 PAD 闭环前请先跑默认 `run-local-demo.ps1` 重新生成 base 导出。
- **为什么没有直接录桌面窗口？** 本机自动化采集更稳定；浏览器画面由 Playwright 驱动真实 Edge 访问真实 API 录制，页面状态、操作与数据均为真实结果；幻灯片/字幕/旁白是演示叠层。正常使用仍可用 `start-opsdesk-demo.cmd` 人工操作。
- **PAD 为什么不自动运行？** 项目约定 PAD 是 Windows 桌面 GUI 流，由人在控制台运行；视频用真实运行截图 + 自动校验脚本，避免伪造"一键自动"。
- **Docker 为什么没有录屏？** 本机没有 Docker CLI，容器由 CI 验证；文档与视频均标注这一边界。
- **旧 base 版视频在哪？** v1.0 的 4 分 36 秒 base 版视频保留在 git 历史中；当前 `docs/demo/opsdesk-demo.mp4` 是 v1.1 rich 版。
