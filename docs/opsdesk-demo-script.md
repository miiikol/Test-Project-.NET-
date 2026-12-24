# OpsDesk 演示脚本与视频分镜（3–5 分钟）

- 日期：2026-12-17（2026-12-24 注明：视频与截图对应 base 档 8 条基线，多角色丰富演示档未重录）
- 视频文件：[docs/demo/opsdesk-demo.mp4](demo/opsdesk-demo.mp4)（1280×720，约 4 分 36 秒，H.264 + AAC，中文旁白 + 画面字幕）
- 封面：[docs/images/opsdesk-demo-cover.png](images/opsdesk-demo-cover.png)
- 关联：[README](../README.md)、[architecture.md](architecture.md)、[opsdesk-web.md](opsdesk-web.md)、[opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)、[business-analysis.md](business-analysis.md)

## 1. 录制说明（真实性与边界）

- 浏览器段落为**真实应用画面**：由 Playwright 驱动本机 Edge 访问真实启动的 `OpsDesk.Api`（Production + 显式本地演示开关 + 全新临时种子库），打开 `/app/` 逐项操作并采集画面；画面底部字幕与右上角角标为演示叠层，不改变业务页面。由于无头 Edge 在 Fluent Toast 浮层存在时截图会出现空白合成帧（仅采集问题，DOM 与真实浏览器显示正常），采集时在操作成功并确认业务状态后先关闭瞬时 toast 再取帧；页面状态、数据与流程均为真实结果。
- 终端段落展示 `scripts/run-local-demo.ps1` 的**真实运行输出摘录**；PAD 段落使用 Week21 本机真实 PAD 运行截图（`opsdesk-pad-daily-live.png`、`opsdesk-pad-high-live.png`）与 `scripts/verify-pad-live.ps1` 的真实校验结果。
- 旁白由 Windows 中文 TTS（Microsoft Huihui Desktop）合成；视频只做片段拼接与字幕/旁白叠层，**不伪造** Teams/云端画面、不伪造 PAD 自动运行（桌面 GUI 流仍由人手动运行）、不展示任何密钥或 token。
- Docker 本机未安装，未录制 Docker 启动画面；容器证据以 CI `OpsDesk Docker Build / Smoke` job 为准并在分镜中说明。
- **Week24 多角色补充（未重录）**：视频、10 张前端截图与 PAD 输出均对应 **base 档 8 条工单**；后续新增的 8 个多角色/多部门演示账号（登录页两列布局）与 `run-local-demo.ps1 -RichDemo`（24 条跨部门工单）未重录进视频，分镜 S04 的登录页画面为 Week23 三账号版本。S10 数字卡中的 104/220 为录制时口径，当前测试为 **108/224**；登录限流默认仍 5 次/分钟且可通过 `Auth:LoginRateLimit:PermitLimit` 配置（本地演示脚本设 100 以支持 8 账号切换）。

## 2. 分镜表（与视频时间点对应）

| 时间 | 场景 | 画面 | 操作 / 预期 | 旁白 |
| --- | --- | --- | --- | --- |
| 0:00–0:19 | S01 标题 | 深蓝标题页 + 真实 Admin 仪表盘截图 | 标题、一句定位、技术栈 chip | 你好，这是 OpsDesk，一个设备维保工单闭环平台。它把报修、派单、处理、高风险审批、关闭与重开，以及日报和高优先级清单，放进同一个本地系统里。 |
| 0:19–0:42 | S02 业务问题 | 左 AS-IS 现状 / 右 TO-BE 闭环 | 4 条痛点 + 6 步闭环 + 规则提示 | 设备科过去靠电话、邮件和 Excel 登记：容易漏单，高风险维修缺少审批，关闭也没有完整审计，日报全靠手工。OpsDesk 让每张工单都有负责人、有审批、有历史、有可验证的自动化输出。 |
| 0:42–1:06 | S03 启动 | 终端窗口（`run-local-demo.ps1` 真实输出摘录） | STEP 1/6 前端构建 → STEP 2/6 API → STEP 3/6 全新 SQLite → STEP 4/6 `/demo.html` + `/app/` 均 200 → STEP 5/6 对账 PASS → STEP 6/6 导出 8 行/10 列/823 字节/BOM | 项目本地优先。运行 run-local-demo 脚本，它会自动构建前端和 API，用全新 SQLite 迁移并写入 8 条种子工单，检查 `/app/` 页面，完成 PAD 对账并导出 CSV。不需要云租户，也不把密钥写进仓库。 |
| 1:06–1:23 | S04 登录（真实录屏） | `/app/` 登录页：品牌区 + 演示账号 + 表单 | 点击 `demo-account-admin` 填入 → 登录 → 进入 Dashboard；字幕说明 sessionStorage 与 401 回登录 | 打开新版前端 `/app/`，用演示账号 admin 登录。登录走真实 JWT，令牌存在 sessionStorage；401 过期会自动清理会话并回到登录页。 |
| 1:23–1:39 | S05 Dashboard（真实录屏） | KPI 4 卡 + 状态/优先级分布 + 待审批队列 + 近期工单 | 向下滚动展示分布与队列后回到顶部 | 仪表盘给出关键数字：High 未闭环 3 条、待审批 3 条、可见 8 条、已关闭 3 条；下方是状态和优先级分布、待审批队列与近期工单。 |
| 1:39–2:04 | S06 列表 + 详情 + 409（真实录屏） | 工单列表 → #1 详情 → 确认弹窗 → 错误横幅 | 状态筛选 `InProgress` → 重置 → 搜索「空压机」→ 打开 #1 → 点击关闭 → 确认 → 409 `approval_pending` 可读提示（审批未通过（Pending）） | 工单列表支持状态、优先级、部门和关键字筛选，并按角色范围返回。打开 1 号空压机异响，它是最新的 High 待审批工单。直接关闭，后端返回 409 approval_pending，页面把子错误码翻译成可读提示。 |
| 2:04–2:25 | S07 审批 → 关闭 → 重开（真实录屏） | 审批弹窗（带意见）→ 已通过 → 关闭确认 → 已关闭 → 重开确认 → 新 Pending | 审批通过填入意见 → 关闭 → 滚动看时间线 → 重开 High → 审批记录新增 Pending、action-hint 提示待审批 | 填写意见并审批通过后，关闭按钮才真正可用。关闭成功，状态与时间线同步更新。再点击重开，High 会自动新建一条 Pending 审批，旧审批保留审计，需要再次审批才能关闭。 |
| 2:25–2:44 | S08 导出报表 + 审批队列（真实录屏） | 导出与报表页 → 导出结果 → High+未闭环 / PAD 步骤 → 审批队列 | 点击导出 CSV（真实下载）→ 展示已导出与清单 → 进入审批队列，给 #5 填意见并通过 → 队列由 3 条刷新为 2 条 | 导出与报表页只允许 Admin 导出 CSV，带 UTF-8 BOM 和固定 10 列表头，同时展示 High 加未闭环清单与 PAD 步骤。审批队列集中所有 Pending 审批，通过后自动刷新。 |
| 2:44–3:17 | S09 PAD 实时闭环 | 两张真实 PAD 运行截图 + 校验输出条 | TicketDailyReport（6/2/2/2/3/5 + 6 行）与 HighPriorityOpenTickets_Live（10 列/3 行 1,5,7 + 归档），`verify-pad-live.ps1` → `PAD_LIVE: PASS` | 接下来是 PAD 实时闭环。Power Automate Desktop 是桌面 GUI 流，由人手动运行。两条流读取同一份实时导出：日报输出 6、2、2、2、3、5 和 6 行明细；高优先级流输出 1、5、7 三行并归档。最后 verify-pad-live 自动核对，输出 PAD_LIVE: PASS。 |
| 3:17–3:50 | S10 工程化与安全默认 | 数字卡 + 安全/一致性清单 + Docker 多阶段 | 104/220 测试、E2E 30 checks、CI 5 jobs；Production 默认关闭种子/OpenAPI；限流 429；PBKDF2+JWT；单次 SaveChanges；Docker node→sdk→aspnet 非 root/healthcheck/volume | 工程与边界同样可验证。核心和全解决方案共 104 和 220 个离线测试，浏览器 E2E 30 项检查；CI 有 5 个 job，包括前端构建和 Docker 冒烟。镜像用 Node 构建前端、SDK 发布、非 root 运行，带健康检查和数据卷。Production 默认关闭演示种子和 OpenAPI，登录每分钟限流 5 次。 |
| 3:50–4:17 | S11 诚实边界 | 左「已完成（可核验）」/ 右「边界 / 待租户」 | 左右对照 6+6 条边界；底部声明「不伪造云上结果」 | 没有伪造云上结果：当前没有 M365 或 Entra 租户，Dataverse、Teams、Graph 只作为 v0 附录和预研；SQLite 是单机，JWT 无刷新令牌，限流是单实例内存，PAD 需桌面手动，Docker 本机没跑、以 CI 为准。边界都写在文档里。 |
| 4:17–4:36 | S12 结尾 | 仓库与文档清单 | GitHub 地址、tag `v1.0-opsdesk`、README/architecture/ADR/demo-script/interview-guide | 代码、架构文档、四份 ADR、演示脚本和面试指南都在仓库 README。OpsDesk 不堆功能，而是把一条业务闭环做完整、讲清楚、可复现。谢谢观看。 |

## 3. 完整旁白稿

```text
S01 你好，这是 OpsDesk，一个设备维保工单闭环平台。它把报修、派单、处理、高风险审批、关闭与重开，以及日报和高优先级清单，放进同一个本地系统里。

S02 设备科过去靠电话、邮件和 Excel 登记：容易漏单，高风险维修缺少审批，关闭也没有完整审计，日报全靠手工。OpsDesk 让每张工单都有负责人、有审批、有历史、有可验证的自动化输出。

S03 项目本地优先。运行 run-local-demo 脚本，它会自动构建前端和 API，用全新 SQLite 迁移并写入 8 条种子工单，检查 /app/ 页面，完成 PAD 对账并导出 CSV。不需要云租户，也不把密钥写进仓库。

S04 打开新版前端 /app/，用演示账号 admin 登录。登录走真实 JWT，令牌存在 sessionStorage；401 过期会自动清理会话并回到登录页。

S05 仪表盘给出关键数字：High 未闭环 3 条、待审批 3 条、可见 8 条、已关闭 3 条；下方是状态和优先级分布、待审批队列与近期工单。

S06 工单列表支持状态、优先级、部门和关键字筛选，并按角色范围返回。打开 1 号空压机异响，它是最新的 High 待审批工单。直接关闭，后端返回 409 approval_pending，页面把子错误码翻译成可读提示。

S07 填写意见并审批通过后，关闭按钮才真正可用。关闭成功，状态与时间线同步更新。再点击重开，High 会自动新建一条 Pending 审批，旧审批保留审计，需要再次审批才能关闭。

S08 导出与报表页只允许 Admin 导出 CSV，带 UTF-8 BOM 和固定 10 列表头，同时展示 High 加未闭环清单与 PAD 步骤。审批队列集中所有 Pending 审批，通过后自动刷新。

S09 接下来是 PAD 实时闭环。Power Automate Desktop 是桌面 GUI 流，由人手动运行。两条流读取同一份实时导出：日报输出 6、2、2、2、3、5 和 6 行明细；高优先级流输出 1、5、7 三行并归档。最后 verify-pad-live 自动核对，输出 PAD_LIVE: PASS。

S10 工程与边界同样可验证。核心和全解决方案共 104 和 220 个离线测试，浏览器 E2E 30 项检查；CI 有 5 个 job，包括前端构建和 Docker 冒烟。镜像用 Node 构建前端、SDK 发布、非 root 运行，带健康检查和数据卷。Production 默认关闭演示种子和 OpenAPI，登录每分钟限流 5 次。

S11 没有伪造云上结果：当前没有 M365 或 Entra 租户，Dataverse、Teams、Graph 只作为 v0 附录和预研；SQLite 是单机，JWT 无刷新令牌，限流是单实例内存，PAD 需桌面手动，Docker 本机没跑、以 CI 为准。边界都写在文档里。

S12 代码、架构文档、四份 ADR、演示脚本和面试指南都在仓库 README。OpsDesk 不堆功能，而是把一条业务闭环做完整、讲清楚、可复现。谢谢观看。
```

## 4. 录制前检查清单（复现/重录）

1. **干净环境**：确认工作区无未提交改动；`git status` 干净；`docs/demo/opsdesk-demo.mp4` 之外无临时大文件。
2. **构建与一键演示**：

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -KeepRunning
   # 脚本 STEP 1/6 自动构建前端，STEP 4/6 校验 /app/ 200；记下输出的临时 DB 与 WEB_APP 地址
   ```

   也可以用 `scripts/run-web-e2e.ps1` 起一个全新种子库 Production API（端口 18092）录屏。
3. **浏览器状态**：关闭旧标签页/无关通知；使用 1280×720 视口；不打开 DevTools/网络面板，避免 token 入镜；演示账号一键填入即可，不显示密钥。
4. **PAD 截图与校验**：确认 `docs/images/opsdesk-pad-daily-live.png`、`opsdesk-pad-high-live.png` 为最新真实截图；运行 `scripts/verify-pad-live.ps1` 确认 `PAD_LIVE: PASS`；PAD 桌面流不放入录屏自动执行。
5. **数字核对**：当前仓库 OpsDesk **108** / 全方案 **224** / E2E 30 / CI 5 job / base 种子 8 工单（High 未闭环 3：`#1/#5/#7`；待审批 3；已关闭 3；Employee 可见 4、Engineer 2）；`-RichDemo` 为 24 条（8 个多角色账号）。注：视频 S10 数字卡录制时为 104/220，旁白与画面保持一致，重录时再更新。
6. **录屏**：可用 Windows Game Bar（Win+G）或 OBS 录真实浏览器操作；本视频由 Playwright 真实页面逐帧采集 + 中文字幕叠层 + Windows 中文 TTS 旁白 + ffmpeg H.264 合成，未使用假数据界面或云上伪造画面。
7. **发布检查**：核对 README 视频链接、`docs/images/opsdesk-demo-cover.png`、视频时长与体积；确认视频内无密钥/token/本地敏感路径（终端片段只有临时 GUID 数据库路径与本地仓库路径）。

## 5. 常见问题

- **为什么视频不是直接录桌面窗口？** 本机为无桌面/自动化优先环境，使用 Playwright 驱动真实 Edge 访问真实 API 采集真实页面帧，再叠加字幕与旁白；画面内容全部来自真实运行结果，业务交互与 E2E 一致。
- **PAD 部分为什么是截图而不是程序自动运行？** PAD 是 Windows 桌面 GUI 流，按项目约定必须由人手动运行；用真实运行截图 + `verify-pad-live.ps1` 自动校验，避免伪造“一键自动”。
- **Docker 为什么没有录屏？** 本机没有 Docker CLI，容器构建/健康/挂载持久化以 CI `OpsDesk Docker Build / Smoke` 为证据；文档与视频都明确标注。
- **更新视频/更换旁白**：修改旁白稿后重新合成中文 WAV（Windows `System.Speech` Huihui 或真人录音），按分镜表重新采集浏览器画面并拼接；或直接用 OBS/Game Bar 按第 4 节清单录制。
