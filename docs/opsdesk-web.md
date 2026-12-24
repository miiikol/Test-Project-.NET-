# OpsDesk 新版 Web 前端（Week23，React + Fluent UI；Week24 补充多角色演示账号）

- 日期：2026-12-16（2026-12-24 补充：登录页 8 个多角色/多部门演示账号与 `-RichDemo` 说明）
- 范围：`apps/opsdesk-web`（React 19 + TypeScript + Vite 8 + Fluent UI 9）→ 构建产物由 `OpsDesk.Api` 同源托管在 `/app/`
- 关联：[README](../README.md)、[dataverse-prototype.md](dataverse-prototype.md)、[business-analysis.md](business-analysis.md)、[opsdesk-ops.md](opsdesk-ops.md)、[opsdesk-pad-e2e.md](opsdesk-pad-e2e.md)

## 1. 定位与技术栈

在保留 `/demo.html` 原生单文件工作台作为保底的前提下，新增一套商业产品形态的 Web 前端：

| 项 | 选型 | 说明 |
| --- | --- | --- |
| 框架 | React 19.3.1 | 与 `teams-app/tab` 同源，复用团队既有技术栈 |
| 语言 | TypeScript 7.0.2 | strict + `noUnusedLocals`/`noUnusedParameters`，`tsc -b` 纳入构建 |
| 构建 | Vite 8.4.2（锁定版本） | 通过 `overrides` 固定 `rolldown` 1.4.0，规避 1.5.1 Windows 原生绑定损坏问题 |
| UI | Fluent UI 9（`@fluentui/react-components` 9.75.3、`@fluentui/react-icons` 2.0.348） | Microsoft 风格，与 M365/Power Platform 叙事一致；不引入 Ant Design/MUI |
| 路由 | 自实现 hash 路由（`useSyncExternalStore` 监听 `hashchange`） | 不改后端 SPA 路由，静态托管零配置 |
| 图表 | 纯 CSS/SVG 条形图（`BarChart.tsx`） | 初期不引入 Recharts 等重库 |
| E2E | `playwright-core` + 本机 Edge（`channel: 'msedge'`） | 脚本在 `apps/opsdesk-web/e2e/opsdesk-web.e2e.mjs` |

目录结构：

```text
apps/opsdesk-web/
  index.html                 标题与 #root 挂载点（base=/app/）
  vite.config.ts             dev 代理 + 构建输出到 ../../src/OpsDesk.Api/wwwroot/app
  package.json / package-lock.json
  tsconfig*.json
  src/
    main.tsx / App.tsx       入口：FluentProvider(webLightTheme) + Toaster + AuthProvider + 路由分发
    api.ts                   DTO 类型、fetch 封装、Bearer 注入、401 处理、CSV 导出下载
    auth.tsx                 会话状态、过期提示、401 事件回登录页
    session.ts               sessionStorage 读写/清理（key: opsdesk_app_session）
    router.ts                hash 解析与导航（#/dashboard、#/tickets/:id 等）
    toast.tsx                统一 toast 封装（Toaster id: opsdesk-toaster）
    errors.ts                ProblemDetails 错误码 → 中文可读文案（含 429 特判）
    format.ts                角色/状态/优先级/动作标签、时间格式化、排序
    pending.ts               从工单列表推导待审批队列（最新审批为 Pending）
    hooks.ts                 useTickets / useTicketDetail（AbortController + 手动 reload）
    pages/                   Login / Dashboard / Tickets / TicketDetail / Approvals / Reports
    components/              AppShell、KpiCard、BarChart、Badges、States、PageHeader
    styles.css               设计 token、布局、表格→移动卡片、390px 媒体查询、:focus-visible
  e2e/opsdesk-web.e2e.mjs    Playwright E2E（30 checks）
```

## 2. 开发与构建

### 2.1 本地开发（Vite 代理）

```powershell
# 方式 A（推荐）：一键构建前端 + 启动 API（STEP 1/6 自动 npm ci/run build，STEP 4/6 校验 /app/ 200）
powershell -ExecutionPolicy Bypass -File scripts\run-local-demo.ps1 -KeepRunning
# 浏览器打开 http://127.0.0.1:18090/app/

# 方式 B：开发模式（热更新）
# 终端 1：启动 API（默认 18090，需 Jwt__SigningKey）
dotnet run --project src/OpsDesk.Api --launch-profile http

# 终端 2：启动前端开发服务器（5174，/api 与 /health 代理到 http://127.0.0.1:18090）
cd apps\opsdesk-web
npm install
npm run dev
# 浏览器打开 http://localhost:5174/app/
```

- 代理目标固定在 `vite.config.ts`：`/api`、`/health` → `http://127.0.0.1:18090`。
- 开发端口 `strictPort: true`，被占用时直接报错，避免静默换端口。

### 2.2 生产构建与同源托管

```powershell
cd apps\opsdesk-web
npm run build        # tsc -b && vite build → ../../src/OpsDesk.Api/wwwroot/app
```

- 产物输出：`src/OpsDesk.Api/wwwroot/app/`（`index.html` + `assets/*.css|*.js`），**已在 `.gitignore` 忽略**，由构建生成，不入库。
- `Program.cs` 使用现有 `UseDefaultFiles()` + `UseStaticFiles()` 托管 `wwwroot`，因此 `/app/` 直接命中 `wwwroot/app/index.html`。
- 精确路径中间件：`GET /app` → 302 `/app/`（用 `Request.Path == "/app"` 判断，避免 `MapGet("/app")` 同时匹配 `/app/` 造成重定向循环）；测试 `ApiTests.AppRoute_RedirectsToTrailingSlashForStaticShell` 覆盖。
- `/demo.html` 旧版工作台保留为保底；`/` 仍重定向 `/demo.html`，不改后端 SPA 路由。

## 3. 路由与页面

Hash 路由，默认 `#/dashboard`：

| 路由 | 页面 | 角色 | 说明 |
| --- | --- | --- | --- |
| `#/login` | 登录页 | 匿名 | 左品牌区 + 演示账号一键填入（8 个多角色/多部门账号：`admin`/`admin2`、`engineer`/`engineer2`/`engineer3`、`employee`/`employee2`/`employee3`，两列布局，仅本地演示；底部提示 `run-local-demo.ps1 -RichDemo`）；右侧 `#login-username`、`#login-password`、`#login-submit`；错误/过期提示；`/demo.html` 保底链接 |
| `#/dashboard` | 仪表盘 | 全部 | 4 张 KPI 卡：High 未闭环、待审批、可见工单、已关闭；状态分布与优先级分布条形图；待审批队列（Admin 可点进详情，非 Admin 显示说明）；近期工单列表 |
| `#/tickets` | 工单列表 | 全部 | 关键字/状态/优先级/部门筛选、排序、6 条/页分页、结果摘要；数据由服务端按角色范围过滤（base 档：Employee `employee` 仅自己 4 条 / Engineer 本部门未闭环 / Admin 全部 8 条；rich 档 24 条按账号与部门范围可见）；桌面表格 ≤700px 切换为卡片 |
| `#/tickets/:id` | 工单详情 | 全部 | 基础信息 KV、版本 chip、审批记录（最新标记）、历史时间线、操作区；Admin 可按状态执行审批通过/驳回、重新发起审批、关闭、重开；按钮禁用时 `title` + 提示文案说明原因（如 Employee 只读视角、High 待审批）；确认弹窗；409 子错误码可读展示（`approval_pending`/`approval_rejected`/`approval_missing`/`concurrency_conflict` 等） |
| `#/approvals` | 审批队列 | Admin | 仅管理员；从工单列表拉取 `approvalRequired && status != Closed` 的工单详情，取最新审批为 Pending 的项；每项可填可选意见后通过/驳回，操作成功后自动从队列移除并重新加载 |
| `#/reports` | 导出与报表 | 全部（导出仅 Admin） | CSV 导出卡（仅 Admin 可点击，展示导出文件名/大小与下载结果）；High + 未闭环清单（与 PAD 高优先级口径一致，种子 3 条 `#1/#5/#7`）；PAD 三步演示步骤（`run-local-demo` → PAD 手动两条流 → `verify-pad-live.ps1`）；`/demo.html` 保底链接 |
| `#/not-found` | 未匹配路由 | — | 兜底提示与返回仪表盘入口 |

## 4. 认证与会话

- 登录调用 `POST /api/auth/login`（`{ username, password }`，`username` 即 `EmployeeNo`），返回 `{ accessToken, tokenType, expiresAt, user{employeeNo,name,role,department} }`。
- 会话保存在 `sessionStorage`（key `opsdesk_app_session`），刷新保持、关标签页清除；`readSession()` 会校验 `expiresAt`，已过期自动清理。
- `api.ts` 自动附带 `Authorization: Bearer <token>`；任何 `/api/*` 返回 401 时：清理会话 → 派发 `opsdesk:unauthorized` 事件 → `AuthProvider` 提示「登录已过期，请重新登录」并回到登录页。
- 退出登录清空 `sessionStorage` 并回登录页。
- 角色导航：侧栏 4 项（仪表盘/工单/审批队列/导出与报表），审批队列仅 Admin 显示；非 Admin 直接访问 `#/approvals` 会看到「审批队列仅 Admin 可用」。
- 登录错误可读展示：`invalid_credentials` 401、`validation` 400、`rate_limited` 429（提示尝试频率与 `Retry-After` 等待秒数）、网络错误。
- 不使用 `localStorage`/Cookie；演示账号仅在 `Seed__DemoUsers=true` 时存在（Production 默认不写入，登录页底部有说明）。
- 多角色演示：登录页 8 个账号可一键填入以切换 Admin / Engineer / Employee（2/3/3 个，覆盖 Facility / Production / Logistics 三个部门）；本地演示脚本显式设 `Auth:LoginRateLimit:PermitLimit=100`，避免分钟级限流打断快速切换（生产默认仍 5 次/分钟）。

## 5. 产品状态与可访问性

- **Skeleton**：仪表盘/详情使用 `PageSkeleton`，列表使用 `ListSkeleton`，避免布局跳动。
- **空态**：筛选无结果（`tickets-empty` + 清除筛选按钮）、审批队列为空（`approvals-empty`）等均有明确文案与下一步操作。
- **错态**：页面级 `ErrorState`（含重试按钮）；操作级 `ActionErrorBanner`（`data-testid="action-error"`，展示 HTTP 状态、错误码中文标签与详情）。
- **Toast**：统一 `useNotify()`，成功/信息 3.5s、错误 6s；`Toast` 带 `data-testid="app-toast"` 供 E2E 等待消失后再截图。
- **确认弹窗**：关闭/重开/审批等写操作前弹出确认 Dialog（`#dialog-confirm`），审批可填意见（`#dialog-comment`）；弹窗关闭后等待退场完成再继续。
- **按钮禁用原因**：禁用按钮同时设置 `title` 与页面内 `action-hint` 文案（角色、审批状态、已关闭等）。
- **键盘与焦点**：交互元素使用原生按钮/输入控件，全局 `:focus-visible` 焦点环；Dialog/Toast 由 Fluent UI Portal 管理焦点。
- **响应式**：≥720px 左侧固定导航；≤700px 顶部汉堡菜单 + 侧滑抽屉（`.sidebar-open` + 遮罩），工单表格切换为卡片布局；390×844 实测无横向溢出。

## 6. 明确不做（防范围爆炸）

不做深色模式、国际化/多语言、拖拽看板、复杂动画、假数据图表、通知中心、移动 App、SSO/Entra、在线聊天或 Copilot。界面复杂度靠一致性与完成度控制，后续再评估。

## 7. E2E（Playwright，30 checks）

一键脚本 `scripts/run-web-e2e.ps1`：

```powershell
# 默认：构建前端 → 构建 API → 用临时 SQLite 启动 Production API（显式 Seed/OpenApi 开关、随机 JWT 密钥、端口 18092）→ 运行 E2E → 清理进程与环境变量
powershell -ExecutionPolicy Bypass -File scripts\run-web-e2e.ps1
# 同时输出证据截图到 docs\images
powershell -ExecutionPolicy Bypass -File scripts\run-web-e2e.ps1 -ScreenshotDir D:\work\dotnet-m365-learning\docs\images
# 可选参数：-Port <port> -SkipWebBuild -SkipApiBuild -ScreenshotDir <dir>
```

覆盖链路（按脚本顺序）：

1. 登录页渲染与标题，admin 登录；
2. Dashboard KPI（High 未闭环 3 / 待审批 3 / 可见 8 / 已关闭 3）、当前用户 admin/Admin、待审批项 #1；
3. 工单列表组合筛选（Closed + High → 1 条）、无结果空态、清除筛选、搜索「空压机」定位 #1；
4. 工单详情 #1：待审批（Pending）提示；
5. 直接关闭 → 409 `approval_pending` 可读错误（`approvals-list` 相关提示）；
6. 审批通过（带意见）→ 可关闭；
7. 关闭成功（已关闭 / 工单已关闭）；
8. 重开 High → 自动新建 Pending 重新审批；
9. 导出与报表：High+未闭环 #1/#5/#7 共 3 条；CSV 下载校验文件名为 `opsdesk-tickets-*.csv`、UTF-8 BOM、固定 10 列表头、8 行数据（E2E 固定使用 base 档 8 条）；
10. 审批队列：3 条 Pending（#1/#5/#7）→ 带意见通过 #5 → 自动刷新为 2 条；
11. 移动端 390×844：导航抽屉开关、Dashboard 与工单卡片无横向溢出；
12. 退出登录切 employee：可见 4 条、导航无审批队列、详情按钮禁用并展示只读原因、导出禁用、`#/approvals` 提示 Admin 专属；
13. 退出清会话；全程无未捕获 pageerror 与异常 console error。

当前证据截图（`docs/images/`，**v1.1 rich 档**，15 张）：

| 截图 | 说明 |
| --- | --- |
| `opsdesk-web-login.png` | 登录页（8 个多角色/多部门演示账号两列一键填入；Production 默认不写入演示账号的提示） |
| `opsdesk-web-dashboard.png` | admin2 仪表盘（rich：High 未闭环 8 / 待审批 6 / 可见 24 / 已关闭 8、分布图、待审批队列、近期工单） |
| `opsdesk-web-tickets.png` | 工单列表（rich 24 条；筛选/排序/分页；服务端按角色与部门限定范围） |
| `opsdesk-web-ticket-detail.png` | 工单详情 #14 冲压机液压油温高（High / InProgress / Pending、审批记录、时间线） |
| `opsdesk-web-approval-409.png` | #14 直接关闭被 409 `approval_pending` 拦截的可读错误（状态码 + 子错误码） |
| `opsdesk-web-ticket-closed.png` | 审批通过后关闭成功（#14） |
| `opsdesk-web-ticket-reopened.png` | 重开 High 自动新建 Pending（#14 v4） |
| `opsdesk-web-ticket-rejected.png` | #20 叉车电池鼓包：最新审批已驳回（可重新发起审批） |
| `opsdesk-web-reports.png` | 导出与报表（rich 导出 24 行 / 10 列；High+未闭环 8 条；PAD 使用 base 8 条基线的说明） |
| `opsdesk-web-approvals.png` | 审批队列（rich 6 条 Pending：#1/#5/#7/#9/#14/#16） |
| `opsdesk-web-role-engineer2.png` | engineer2（Production 工程师）仪表盘：仅本部门未闭环 7 条、审批/关闭只读 |
| `opsdesk-web-role-employee2.png` | employee2（Logistics 员工）仪表盘：仅自己的 5 条、无审批队列 |
| `opsdesk-web-role-employee2-tickets.png` | employee2 工单列表（5 条，仅本人创建） |
| `opsdesk-web-mobile-dashboard.png` | 390px 移动端 Dashboard（rich） |
| `opsdesk-web-mobile-tickets.png` | 390px 移动端工单卡片（rich） |

> E2E 脚本（`opsdesk-web.e2e.mjs`）固定使用 **base 档 8 条**；运行 `run-web-e2e.ps1` 如指定 `-ScreenshotDir docs\images` 会把同名图片覆盖为 base 版。当前仓库的 15 张图片是 v1.1 rich 截图，日常复跑 E2E 建议用临时目录（如 `-ScreenshotDir .tmp\e2e-shots`），不要覆盖 rich 证据。rich 截图由独立 Playwright 采集（8 账号登录、admin2/#14/#20、engineer2/employee2），PAD 截图仍为 base 档。

## 8. 构建集成

- **CI 新增 job `opsdesk-web`（OpsDesk Web Build）**：ubuntu-latest + Node 24 + npm cache（`apps/opsdesk-web/package-lock.json`）→ `npm ci` → `npm run build` → 上传 artifact `opsdesk-web`（`src/OpsDesk.Api/wwwroot/app`）。
- **Docker**：`Dockerfile.opsdesk` 新增 `node:24-alpine AS web-build` 阶段（先复制 `package.json`/`package-lock.json` 做 `npm ci` 层缓存，再复制源码 `npm run build`），SDK 阶段把 `/src/src/OpsDesk.Api/wwwroot/app/` 复制进 `src/OpsDesk.Api/wwwroot/app/` 后发布；`.dockerignore` 排除 `**/node_modules`、`**/*.tsbuildinfo` 与 `src/OpsDesk.Api/wwwroot/app`，镜像内始终重新构建前端。
- **CI `opsdesk-docker`**：容器健康后新增冒烟 `curl -fsS http://localhost:18090/app/ | grep -q '<div id="root">'`；既有 `/demo.html` 断言保留。
- **依赖锁定**：`package.json` 锁 `vite` 8.4.2 并通过 `overrides` 固定 `rolldown` 与 `@rolldown/binding-win32-x64-msvc` 为 1.4.0；提交 `package-lock.json` 支持 `npm ci`（lock 内含 Linux 绑定 1.4.0，Docker/CI 可用）。

## 9. 验证记录（2026-12-16）

- `npm run build`（`apps/opsdesk-web`）：通过；产物 `index.html` 0.53 kB、CSS 22.24 kB、JS 605.79 kB（Vite 提示 >500 kB 未拆包，见 §10）。
- `scripts/run-web-e2e.ps1 -ScreenshotDir <临时目录>`：退出码 0，`WEB_E2E: PASS (30 checks)`、`WEB_E2E_SCRIPT: PASS`；E2E 仍使用 **base 档 8 条**，不覆盖当前 15 张 rich 截图。
- `dotnet test DotNetM365Learning.sln -c Release`：**224/224**（OpsDesk **108/108**，含 Week24 多角色补充 `RichDemoSeedTests` 3 + 可配置限流 1；Maintenance.Api 70 + GraphDemo 12 + TicketBot 34）。
- `scripts/run-local-demo.ps1`（Week24 起 6 步；STEP 1/6 自动构建前端、STEP 4/6 同时校验 `/demo.html` 与 `/app/` 200）：`APP: .../app/ -> HTTP 200 (root div)`、`RECONCILE: PASS`、`EXPORT: PASS`、`WEB_APP: .../app/`；`scripts/verify-pad-live.ps1`：`PAD_LIVE: PASS`（PAD 链路不受影响）。
- 容器：本机无 Docker，`Dockerfile.opsdesk` 新阶段与 `/app/` 冒烟以 CI `opsdesk-web` 与 `opsdesk-docker` job 结果为准。
- **v1.1 收尾（2026-12-24）**：登录页 8 账号两列布局在 1280×720 与 390px 均无横向溢出；`run-local-demo.ps1 -RichDemo` 下 `employee2` 可见 5 条、`engineer3` 可见 4 条、`admin2` 可见 24 条且待审批 6 条；前端 15 张 rich 截图（登录/仪表盘/列表/#14 详情/409/关闭/重开/#20 驳回/报表/审批队列/engineer2/employee2/employee2 列表/移动端）已更新；导出提示按当前可见条数动态显示，不再写死“8 条种子”。E2E（30 checks）仍固定 base 档；PAD 截图/输出保持 base 档。
- 录制专用开关：`apps/opsdesk-web/src/toast.tsx` 支持 `window.__OPSDESK_CAPTURE__ = true` 时关闭瞬时 toast（仅用于无头 Edge 录屏，避免 Fluent Toast 门户导致合成帧空白）；正常使用与 E2E 不设置，toast 行为不变。

## 10. 已知边界与后续

- **前端产物不入库**：`src/OpsDesk.Api/wwwroot/app/` 被 `.gitignore` 忽略；`scripts/run-local-demo.ps1` 的 STEP 1/6 会自动 `npm ci`（缺 `node_modules` 时）+ `npm run build` 并在 STEP 4/6 校验 `/app/` 200（干净克隆直接可用）；`scripts/run-web-e2e.ps1` 也会自动构建；仅手动 `dotnet run` 时需要先执行 `npm run build`（Docker 镜像内由 Node 阶段重建）。无 Node 环境或想跳过构建时，`run-local-demo.ps1 -SkipWebBuild` 仍可使用 `/demo.html` 保底。
- **JS 单包约 605 kB（gzip 168 kB）**：暂未做路由级代码分割；如需要可后续按页面动态 import。
- **Hash 路由**：无 History API 深链，刷新/直接访问 URL 片段即可定位；无需后端改路由。
- **浏览器 E2E 依赖本机 Edge**（`msedge` 通道），未进入 CI job；CI 仅验证前端构建与容器 `/app/` 静态壳。
- **token 仍在 `sessionStorage`**：与旧工作台一致，生产需评估 HttpOnly Cookie/CSRF/XSS；无刷新令牌/SSO。
- **演示账号提示**：登录页 8 个演示账号一键填入仅本地演示，Production 默认不写入种子（`Seed__DemoUsers=true` 才写入）；丰富数据需 `Seed__DemoProfile=rich`（`run-local-demo.ps1 -RichDemo` 或 `start-opsdesk.ps1 -RichDemo`），默认 base 8 条。
- **不引入假数据图表/深色模式/国际化**：按 Week23 范围明确不做，后续按需评估。
