# 阶段二验收报告（Teams / Bot / Graph / SharePoint 代码轨）

- 日期：2026-12-14
- 分支基线：`main`（阶段二合并后）
- 结论：**阶段二代码轨完成**。Teams Tab、Ticket Bot、Graph/SharePoint 集成均以「本地可运行 + 离线可测试」交付；
  真实 Teams / Graph / SharePoint / Copilot 调用的部分统一「待租户」，未伪造结果。
- 标签：`v0.2-stage2-code`
- 演示视频：**待录制**（脚本见 [docs/demo-script.md](docs/demo-script.md)，录制后回填链接）

## 1. 验收范围与边界

| 维度 | 范围 | 边界 |
| --- | --- | --- |
| 客户端 | Teams Tab（React + Fluent UI）、Ticket Bot（Agents SDK） | 浏览器本地预览，非真实 Teams 宿主 |
| 服务端 | Maintenance.Api（Minimal API + EF Core） | SQLite 本地库 |
| 微软集成 | Graph 邮件/日历/订阅/webhook、SharePoint 归档 | mock / NoOp 降级，未真实调用 |
| 平台 | Power Platform（Dataverse / PAD） | Dataverse 设计初稿；PAD 脚本版日报流已跑通 |

## 2. 逐项验收

| # | 要求 | 结果 | 证据 |
| --- | --- | --- | --- |
| 1 | 修卡片按钮 URL（改 Tab 地址，可选解析 `?ticket=`）+ 回归测试；点击按钮打开 Tab 而非 401 JSON | ✅ | 默认 `http://localhost:5173/?ticket={id}`；新增回归测试；E2E 点击弹出 `http://localhost:5173/?ticket=1`（Tab 登录页） |
| 2 | 本地三件套 E2E：API 18080 + Tab 5173 + Bot 3978/Playground；重新打包 App；zip 根目录正确 | ✅ | 四进程联调；`maintenance-tab.zip` 根目录为 `manifest.json` + `icons/`；截图见第 3 节 |
| 3 | 写 `docs/stage2-architecture.md`（Teams→API→Graph/SharePoint、权限、安全、Tenant Day） | ✅ | [stage2-architecture.md](docs/stage2-architecture.md) |
| 4 | 录 5–8 分钟演示视频（真实本地 + mock 标注） | ⏸ 待录制 | 分镜与旁白见 [demo-script.md](docs/demo-script.md)；需本机图形界面录制 |
| 5 | 阶段二验收报告 + 复盘 + 追踪表 Week7–12；可选 tag | ✅ | 本文 + [m365-setup.md](docs/m365-setup.md) 追踪表；tag `v0.2-stage2-code` |
| 6 | Day 6：PAD 读 CSV → 日报；PL-900 模块 1；Dataverse 初稿 | ✅（PAD 部分） | Dataverse 初稿 + 样例 CSV/预期输出 ✅；**PAD 两个版本都跑通**：原生 `TicketDailyReport`（34 动作，截图 `docs/images/pad-flow-native.png`）与脚本版「无标题」（截图 `docs/images/pad-flow-working.png`）；PL-900 仍待完成 |

## 3. 验收证据

### 3.1 截图

| 截图 | 内容 |
| --- | --- |
| ![Tab 定位](docs/images/teams-tab-ticket-focus.png) | 从 Bot 卡片跳转 `?ticket=1`，Tab 高亮定位工单 #1 |
| ![Bot 卡片](docs/images/bot-playground-card.png) | Playground 渲染工单卡，按钮「打开工单」 |
| ![Bot echo](docs/images/bot-playground-echo.png) | Playground `hello` → `Echo: hello` |

### 3.2 端到端实测输出

```text
tab login ok
saved teams-tab-ticket-focus.png (url=http://localhost:5173/?ticket=1)
saved bot-playground-card.png
POPUP_URL=http://localhost:5173/?ticket=1
POPUP_IS_LOGIN=true
DONE
```

`POPUP_IS_LOGIN=true` 说明点击「打开工单」后打开的是 Tab（登录页），**不是**需要鉴权的 401 JSON。

### 3.3 测试与 CI

| 测试项目 | 数量 | 说明 |
| --- | --- | --- |
| Maintenance.Api.Tests | 70 | 认证/权限/安全/健康检查/Graph+SharePoint mock |
| GraphDemo.Tests | 12 | 假令牌 + 假 HTTP Handler |
| TicketBot.Tests | 34 | 命令解析/卡片/API 客户端/回复/超时扫描/会话存储 |

- CI 三 job（Build/Test/Coverage、Teams Tab Build、Docker Smoke）在 PR 阶段全部 success。
- 覆盖率门禁：Services + Security ≥ 70%（当前合计 92.52%）。

### 3.4 侧载包结构

```text
teams-app/package/maintenance-tab.zip
  manifest.json
  icons/color.png
  icons/outline.png
```

根目录无额外嵌套文件夹，符合 Teams 打包要求。

## 4. 复盘

### 4.1 做得好的

- **无租户也能真跑**：用 Agents Playground anonymous 模式把 Bot 真实跑通，Echo 与卡片都有端到端证据。
- **降级不阻塞**：Graph / SharePoint 全部 NoOp/可关闭，失败只记 Warning，不影响主流程与测试。
- **测试先行**：116 个离线测试覆盖关键分支，CI 门禁稳定。
- **可回退的跳转**：卡片按钮改为 Tab 地址 + `?ticket=`，彻底避免「点开是 401 JSON」。

### 4.2 踩过的坑与修复

| 问题 | 根因 | 修复 |
| --- | --- | --- |
| Playground 发消息 404 | 用了 `MapAgentRootEndpoint()`，未映射 `/api/messages` | 改 `MapAgentEndpoints(requireAuth: false)` |
| 匿名模式仍 401 | SDK 默认校验入站身份 | `launchSettings.json` 加 `AGENTSSDK_ALLOW_ANONYMOUS=true` |
| `?ticket=` 不生效 | 首帧列表为空时误触发「未找到」并锁定 | 增加「列表非空」守卫，等首页加载后只执行一次 |
| zip 路径反斜杠 | `Compress-Archive` 行为 | 改 `ZipArchive` 显式写 `icons/xxx` 正斜杠 |
| 中文 PDF 变 `?` | 手写 PDF 仅 ASCII | 文档标注，真实中文需 Unicode 字体库（待后续） |

### 4.3 改进项

- Bot 会话引用与超时去重仍是进程内存储，生产需持久化。
- 演示视频尚未录制，需在本机图形界面完成并回填。
- PAD 已跑通两版：原生 `TicketDailyReport`（修复计数顺序、补 For each/两个 Switch/明细写，已清断点并运行正确，截图 `docs/images/pad-flow-native.png`）与脚本版「无标题」（截图 `docs/images/pad-flow-working.png`）；可继续按 Week13 做原生版整理。
- PL-900 模块 1 尚未完成；演示视频仍待录制。
- Copilot 插件模型已文档化，实际接入待租户。

## 5. Week 7–12 里程碑（回溯整理）

| 周 | 目标 | 状态 | 产出 |
| --- | --- | --- | --- |
| Week 7 | Teams Tab 代码轨：manifest / 打包 / SSO 代码 | ✅ | PR #10；`teams-app/**`、`docs/teams-app.md` |
| Week 8 | Bot + Adaptive Cards：Echo / 查询 / 卡片 | ✅ | PR #11；`tools/TicketBot`、`docs/ticket-bot.md` |
| Week 9 | 卡片跳转修复 + 三件套 E2E + 重打包 | ✅ | 本轮；`?ticket=` + 回归测试 + 截图 |
| Week 10 | 阶段二架构与验收文档 | ✅ | `docs/stage2-architecture.md`、本文 |
| Week 11 | Power Platform 起步：Dataverse 初稿 + PAD | ✅ | `docs/powerplatform-data-model.md`、样例 CSV；PAD 脚本版日报流已跑通 |
| Week 12 | 阶段二复盘 + 打 tag + 阶段三规划 | ✅ | `v0.2-stage2-code`；下一阶段规划见第 6 节 |

## 6. 下一阶段（阶段三）候选

1. **租户就绪执行**：按 [stage2-architecture.md](docs/stage2-architecture.md) 的 Tenant Day 清单逐日落地。
2. **持久化**：Bot 会话引用 / 超时去重 / 订阅状态迁到 SQL 或 Redis。
3. **中文 PDF**：引入 Unicode 字体库，替换 `?` 占位。
4. **演示视频**：按脚本录制并回填。
5. **Power Platform**：PAD 脚本版日报流已跑通；可选用原生 PAD 动作再实现一版；Dataverse 表落地并与 API 同步。
