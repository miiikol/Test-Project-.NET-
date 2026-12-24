# ADR-0004：本地优先、Docker 可复现与安全默认值

- 状态：Accepted
- 日期：2026-12-17
- 决策人：项目作者
- 相关文档：[architecture.md](../architecture.md)、[opsdesk-ops.md](../opsdesk-ops.md)、[opsdesk-web.md](../opsdesk-web.md)、[ADR-0002](0002-auth-jwt-demo-seed.md)、[ADR-0003](0003-pad-export-contract.md)

## 背景（Context）

项目没有 M365/Entra/Dataverse 租户，也没有可用的云端环境；但求职作品需要满足：

- 任何人按 README 在本地能快速跑起来（API + 新版前端 + 导出 + PAD 校验）；
- 能用容器证明可复现部署形态（非 root、healthcheck、数据持久化）；
- 直接部署到生产环境时不能默认带公开演示账号或暴露接口文档；
- 所有边界（无租户、本机无 Docker、PAD 桌面手动）都要诚实标注，不伪造结果。

Week22 引入了容器与安全开关，Week23 新增新版 Web 前端后，需要明确整体工程化决策。

## 决策（Decision）

1. **本地优先（Local-first）**：
   - System of Record 为本机 `OpsDesk.Api` + SQLite（`opsdesk.db`）；无云端依赖，无 mock 云调用参与主流程。
   - `scripts/run-local-demo.ps1` 为默认演示入口：**STEP 1/6 自动构建新版前端**（缺 `node_modules` 时 `npm ci`，再 `npm run build`），STEP 2/6 构建 API，STEP 3/6 用全新临时 SQLite 启动，STEP 4/6 检查 `/demo.html` 与 `/app/` 均 200，STEP 5/6 PAD↔API 对账，STEP 6/6 登录导出 CSV；默认退出清理进程，`-KeepRunning` 保留。`-SkipWebBuild` 可跳过前端构建并使用 `/demo.html` 保底。
   - 前端构建产物 `src/OpsDesk.Api/wwwroot/app/` 保持 gitignore，不在仓库保存生成物；由 `run-local-demo.ps1`、`run-web-e2e.ps1`、Docker 镜像与 CI 分别重建。
2. **容器化（本地演示与 CI 验证）**：
   - `Dockerfile.opsdesk` 多阶段：`node:24-alpine` 构建前端 → `sdk:10.0` 发布 API（包含 `wwwroot/app` 与 `wwwroot/demo.html`）→ `aspnet:10.0` 运行时。
   - 运行时最小权限：内置 `app` 用户（UID 1654）、`USER app`、安装 `curl` 供 `HEALTHCHECK /health`、数据卷 `opsdesk-data:/app/data`、`JWT_SIGNING_KEY` 必填（compose 未设置即报错）。
   - `docker-compose.opsdesk.yml`：`18090:8080`，`Production` + 显式 `Seed__DemoUsers=true`/`OpenApi__Enabled=true` 并注明仅本地演示；不修改既有 Maintenance v0 的 `Dockerfile`/`docker-compose.yml`。
3. **安全默认值**：
   - Production 默认 `Seed__DemoUsers=false`、`OpenApi__Enabled=false`；仅显式 `true` 开启（见 ADR-0002）。
   - 登录按 IP 限流默认 5 次/分钟（`Auth:LoginRateLimit:PermitLimit` 可配置；本地演示脚本设 100 支持 8 个演示账号切换；429 `rate_limited`）；密钥只经 User Secrets/环境变量；Demonstration 口令禁止公网使用。
   - 事务边界：审计全部写操作为单次 `SaveChangesAsync`（EF 隐式事务），不拆显式事务，补失败原子性测试；`Version` 乐观并发与 `TicketNumber` 重试保持。
4. **自动化与 CI**：
   - CI 5 个 job：Build/Test/Coverage、Teams Tab Build、OpsDesk Web Build（`npm ci` + `npm run build` + artifact）、OpsDesk Docker Build/Smoke（含 `/app/` 冒烟、登录导出、OpenAPI、restart 持久化）、v0 Maintenance Docker Smoke。
   - 本机无 Docker CLI：Docker 构建/健康/持久化以 CI `opsdesk-docker` 为准，文档与验收如实说明。
   - 浏览器 E2E（Playwright + 本机 Edge）与 PAD 桌面流不进 CI；分别由 `scripts/run-web-e2e.ps1` 与人工步骤 + `verify-pad-live.ps1` 验收。
5. **版本与文档治理**：每次迭代同步 README、业务分析、`dataverse-prototype.md`、`opsdesk-ops.md`、`opsdesk-web.md`、ADR、追踪表与截图；提交信息与注释用中文（用户约定）。

## 备选方案与代价（Alternatives）

| 备选 | 内容 | 为什么不选 / 代价 |
| --- | --- | --- |
| A. 只做本地脚本，不做容器 | 减少构建面 | 无法证明可复现部署形态（非 root/healthcheck/卷持久化）；面试缺少工程化证据 |
| B. 直接把构建产物 `wwwroot/app` 入库 | 克隆即可直接打开 `/app/`，无需 Node | 生成物入库污染提交、易漂移、与源码不同步；正确做法是脚本/镜像构建（本 ADR 新增 STEP 1/6 解决干净克隆体验） |
| C. 依赖云端（Azure Container Apps/Dataverse） | 更接近生产 | 无租户/无云资源，无法真实验收；违背“本地优先、不伪造云上结果” |
| D. Production 默认开启演示种子/OpenAPI | 演示更省事 | 直接部署即带 `admin/Admin#123` 与公开文档，安全底线失守 |
| E. 显式事务包裹所有写操作 | 看起来更“严谨” | 当前每个写操作单次 `SaveChanges` 已是隐式事务；额外显式事务增加嵌套/复杂度，收益低 |
| F. 把 E2E/PAD 强行塞进 CI | 全自动看起来完整 | Playwright 依赖本机 Edge、PAD 是桌面 GUI；不可靠且会制造“假自动”叙事 |

## 后果（Consequences）

### 正面

- 干净克隆后按 README 跑 `run-local-demo.ps1` 即可看到新版前端 `/app/`（脚本自动构建并校验 200）；无 Node 环境时可用 `-SkipWebBuild` 走 `/demo.html` 保底，问题有明确提示。
- 容器与 CI 覆盖了前端构建、`/app/` 静态壳、API 健康、认证导出、持久化，弥补本机无 Docker 的验证缺口。
- 安全默认值 + 限流 + 事务/并发测试形成可讲的“上线前最后一道关”。
- 边界诚实：无租户、SQLite 单机、JWT 无刷新/吊销、限流单实例、PAD 手动、Docker 以 CI 为准，均在文档/验收/面试指南中明确。

### 成本与代价

- **本机依赖 Node**：`run-local-demo.ps1` 默认构建新版前端，需要 Node 24/npm；缺失时脚本会给出清晰错误并支持 `-SkipWebBuild`。
- **构建时间增加**：每次一键演示会执行 `npm run build`（约 1 秒 Vite 构建 + TypeScript 检查），首次干净环境还需 `npm ci`。
- **Docker 本机未实跑**：容器验收依赖 CI；若 CI 环境变化需在具备 Docker 的机器复跑 `docs/opsdesk-ops.md` §2。
- **生产运维空白**：无生产管理员 Bootstrap、无分布式限流/日志指标栈、无 TLS 终止配置（需反向代理）。

### 后续行动

1. 完成 Week23/24 作品包装：架构文档、ADR、演示脚本与视频、面试指南、简历 bullet（本 ADR 为其中一部分）。
2. 生产化（若继续）：Bootstrap CLI、分布式限流与可信代理头、HttpOnly Cookie/刷新令牌、日志指标与告警、按路由拆包前端。
3. 租户就绪（Stretch）：Entra/Teams/Graph/SharePoint/Dataverse 适配到 OpsDesk，而非反向迁就 v0 Maintenance.Api。
