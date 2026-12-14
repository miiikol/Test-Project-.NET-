# 阶段二架构：Teams → API → Graph / SharePoint

> 范围：在不具备 M365 租户的前提下，把「Teams Tab + Bot」「维修工单 API」「Graph / SharePoint 集成」三层
> 做成可本地运行、可测试、可打包的**代码轨**。所有依赖真实租户的调用统一标记「待租户」，不伪造结果。
> 本文是阶段二的总览，细节分别见 [teams-app.md](teams-app.md)、[ticket-bot.md](ticket-bot.md)、
> [graph-integration.md](graph-integration.md)、[sharepoint-archive.md](sharepoint-archive.md)。

## 1. 端到端架构

```mermaid
flowchart LR
  subgraph 客户端
    Tab["Teams Tab<br/>Vite+React+Fluent UI<br/>:5173"]
    Bot["TicketBot<br/>Agents SDK<br/>:3978 /api/messages"]
    PG["Agents Playground<br/>:56150"]
  end

  subgraph 服务端
    API["Maintenance.Api<br/>Minimal API<br/>:18080"]
    DB[("SQLite / SQL Server<br/>EF Core")]
  end

  subgraph Microsoft365["Microsoft 365（待租户）"]
    Graph["Microsoft Graph<br/>邮件 / 日历 / 订阅 / $batch"]
    SP["SharePoint<br/>归档库 + 列表 + 附件"]
  end

  Tab -->|HTTPS + JWT| API
  PG -->|DirectLine| Bot
  Bot -->|JWT 演示账号| API
  API --> DB
  API -->|client credentials| Graph
  API -->|Sites.Selected| SP
  Graph -->|webhook 变更通知| API
```

本地三件套拓扑与端口：

| 组件 | 端口 | 说明 |
| --- | --- | --- |
| Maintenance.Api | 18080 | 业务 API + Graph webhook |
| Teams Tab（Vite） | 5173 | 浏览器本地预览；CORS 白名单已放行 |
| TicketBot | 3978 | Bot 消息端点 |
| Agents Playground | 56150 | anonymous 模式调试 Bot，无需租户 |

## 2. 组件职责

| 组件 | 职责 | 关键代码 |
| --- | --- | --- |
| Teams Tab | 登录、工单列表、创建、关闭；按角色显隐；`?ticket=` 定位 | `teams-app/tab/src/App.tsx`、`api.ts`、`teamsAuth.ts` |
| TicketBot | Echo、`/ticket <id>` 查询、Adaptive Card、主动通知 | `tools/TicketBot/**` |
| Maintenance.Api | 认证 / 工单 / Graph webhook / 压测端点 | `src/Maintenance.Api/**` |
| Graph 服务层 | 邮件 / 日历 / 订阅 / 续订 / 重试 / `$batch` | `src/Maintenance.Api/Graph/**` |
| SharePoint 归档 | HTML + PDF + 附件、列表行、分片上传 | `src/Maintenance.Api/SharePoint/**` |

## 3. 关键数据流

| 场景 | 链路 |
| --- | --- |
| 查询工单 | Tab / Bot → `GET /api/tickets` → EF Core → 返回分页结果 |
| 创建工单 | Tab → `POST /api/tickets` → 入库 → Graph 邮件/日历（`Graph:Enabled=true` 时，失败降级） |
| 关闭工单 | Tab(Admin) → `POST /api/tickets/{id}/close` → 写状态历史 → SharePoint 归档（失败降级，不重复归档） |
| 关闭后跳转 | Bot 卡片「打开工单」→ `http://localhost:5173/?ticket={id}` → Tab 高亮定位 |
| Graph 变更通知 | Graph → `POST /api/graph/webhook` → 校验 `clientState` → 按通知 id 去重 → 业务处理（默认 NoOp） |
| 订阅续订 | `GraphSubscriptionHostedService` 每 5 分钟 `PeriodicTimer` 检查并续订 |
| 主动通知 | `TicketTimeoutWorker` 扫描超时工单 → `ContinueConversationAsync` 推送卡片（默认关闭） |

## 4. 权限模型

### 4.1 API 角色矩阵

| 操作 | Employee | Engineer | Admin |
| --- | --- | --- | --- |
| 查询 / 创建工单 | ✅ | ✅ | ✅ |
| 更新工单（`PUT`） | 403 | ✅ | ✅ |
| 关闭工单（`POST .../close`） | 403 | 403 | ✅ |

策略 `EngineerOrAdmin`、`AdminOnly` 在 `Program.cs` 统一注册；认证失败 401（`WWW-Authenticate: Bearer`），权限不足 403，均为 ProblemDetails + `traceId`。

### 4.2 Graph 权限（待租户）

| 用途 | 权限 | 类型 |
| --- | --- | --- |
| 发送通知邮件 | `Mail.Send` | Application |
| 创建日历事件 | `Calendars.ReadWrite` | Application |
| SharePoint 归档 | `Sites.Selected` | Application（按站点授予最小权限） |
| 读取用户（GraphDemo） | `User.Read` / `User.Read.All` | Delegated / Application |

### 4.3 Bot 身份

| 场景 | 身份 | 说明 |
| --- | --- | --- |
| 本地 Playground | `AGENTSSDK_ALLOW_ANONYMOUS=true` + `AgentClaims` 匿名 | 仅本地，不校验入站 token |
| 真实 Teams 渠道 | Entra AppId + 凭据（托管身份 / 证书） | 需租户，`AddAgentAuthorization` |

## 5. 安全设计

| 维度 | 措施 |
| --- | --- |
| 密码 | PBKDF2-HMACSHA256，16 字节盐、10 万次迭代、固定时间比较 |
| 令牌 | JWT HS256，校验 issuer/audience/签名/有效期，密钥走环境变量或 User Secrets |
| 限流 | 登录按 IP 固定窗口 5 次/分钟，超限 429 + `Retry-After` |
| CORS | 白名单 `Cors:AllowedOrigins`（含 5173），不开放任意来源 |
| 响应头 | `X-Content-Type-Options`、`X-Frame-Options: DENY`、`Referrer-Policy`、`Permissions-Policy`、COOP/CORP、严格 CSP |
| 隐藏栈 | Kestrel `AddServerHeader = false` |
| 错误 | ProblemDetails 统一媒体类型 + `X-Trace-Id`，不泄露堆栈 |
| Webhook | `validationToken` 原样回显；`clientState` 校验；未配置校验串 fail-closed 503；按通知 id 精确去重 |
| Bot | 匿名模式仅本地；真实渠道强制入站身份校验 |
| 密钥 | 不进入仓库；`.env` 已忽略 |

## 6. Tenant Day 清单

> 拿到 M365 租户（或 Azure for Students 的 Entra 租户）后，按下面顺序执行；每项完成后回填验收证据。

### Day 0 — 准备

- [ ] 确认 M365 开发者计划或等效租户可用（含 Teams、SharePoint、Exchange 许可）
- [ ] 管理员开启「自定义应用上传」与「Copilot 访问」（如接 Copilot）
- [ ] 准备开发隧道（把 5173 / 3978 映射为 HTTPS 域名）

### Day 1 — 应用注册（Entra）

- [ ] 注册 `Maintenance-M365`，记录 Client ID / Tenant ID
- [ ] 添加 Graph 权限：`Mail.Send`、`Calendars.ReadWrite`、`Sites.Selected`（+ `User.Read.All` 如需）
- [ ] 管理员同意；创建客户端密钥或改用证书 / 托管身份
- [ ] 配置重定向 URI 与 Teams SSO scope `access_as_user`

### Day 2 — Graph 打通

- [ ] 配置 `Graph:Enabled=true` 与租户/应用参数
- [ ] 验证建单发邮件 + 建日历事件；验证 429/503 重试
- [ ] 创建变更订阅，验证 webhook `clientState` 与去重；确认续订任务运行

### Day 3 — SharePoint 归档

- [ ] 选定站点，授予 `Sites.Selected`
- [ ] 建文档库与 `TicketArchives` 列表
- [ ] 验证关闭工单后 HTML+PDF+附件上传与列表行写入；验证大文件分片

### Day 4 — Teams Tab

- [ ] 用隧道域名替换 manifest `contentUrl` / `validDomains`
- [ ] 侧载 `maintenance-tab.zip`，验证 Tab 加载与 `?ticket=` 定位
- [ ] 接 Teams SSO（`getAuthToken`）→ 后端 Entra JWT 校验

### Day 5 — Bot / 主动通知

- [ ] 注册 Bot（Azure Bot / Teams 渠道），配置 AppId 与凭据
- [ ] 去掉匿名开关，启用入站身份校验
- [ ] 验证 `/ticket`、卡片按钮跳转；开启 `Proactive:Enabled=true` 验证超时提醒

### Day 6 — Copilot（可选）

- [ ] 声明式 agent + API/MCP 动作（见 [copilot-plugin-model.md](copilot-plugin-model.md)）
- [ ] Copilot 连接器同步归档工单进 Graph 语义索引
- [ ] 组织目录发布与权限治理

## 7. 已知限制

- 无租户：Graph / SharePoint / 真实 Teams / 真实 Bot 渠道 / Copilot 均未真实调用，全部走代码轨或 NoOp。
- 订阅状态、webhook 去重、Bot 会话引用与超时去重均为**进程内**存储，多实例需持久化（Cosmos DB / SQL / Redis）。
- PDF 归档为手写最小 PDF（仅 ASCII），中文暂以 `?` 占位，真实中文需 Unicode 字体库。
- Bot 的「打开工单」按钮指向本地 Tab（5173）；真实 Teams 中应替换为隧道域名。
- manifest 的 `id`、`webApplicationInfo`、`validDomains` 为开发占位值，侧载前必须替换。

## 8. 关联文档

- 环境与租户路线：[m365-setup.md](m365-setup.md)
- Teams Tab：[teams-app.md](teams-app.md)
- Ticket Bot：[ticket-bot.md](ticket-bot.md)
- Graph：[graph-integration.md](graph-integration.md)、[graph-permissions.md](graph-permissions.md)
- SharePoint：[sharepoint-archive.md](sharepoint-archive.md)
- Copilot 扩展模型：[copilot-plugin-model.md](copilot-plugin-model.md)
