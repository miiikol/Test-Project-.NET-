# TicketBot：Bot + Adaptive Cards（本地 Playground 实测）

> 目标：在没有 M365 租户的条件下，用 **Microsoft 365 Agents Playground 的 anonymous 模式**把 Bot 真实跑通。
> 本机已实测：Echo、`/ticket <id>` 查询工单、Adaptive Card 卡片与「打开工单」按钮均通过。
> 真实 Teams / Copilot 渠道与 **主动通知（proactive）** 需要租户与凭据，统一标记「待租户」，不伪造调用结果。

## 1. 边界与现状

| 能力 | 状态 | 说明 |
| --- | --- | --- |
| Echo Agent（`/api/messages` :3978） | ✅ 本地实测 | Playground 发送 `hello` → 返回 `Echo: hello` |
| `/help` / `/ticket <id>` 命令 | ✅ 本地实测 | 解析器支持中英文命令，查询 18080 真实 API |
| Adaptive Card（工单号/标题/设备/状态） | ✅ 本地实测 | Playground 渲染卡片，「打开工单」为 `Action.OpenUrl`，按钮可点 |
| 主动通知代码（ConversationReference + ContinueConversationAsync + 超时扫描） | ✅ 代码 + 单测 | 默认 `Proactive:Enabled=false`；真实 proactive 待租户 |
| 真实 Teams / Copilot 渠道上线 | ⏸ 待租户 | 需要 Entra 应用、Bot 注册与凭据 |

## 2. 工程结构

```
tools/TicketBot/                  .NET 10 Web + Microsoft.Agents.Hosting.AspNetCore
  Program.cs                      注册 Agent / 端点 / 依赖
  appsettings.json                API 地址、演示账号、卡片 URL、主动通知开关
  Properties/launchSettings.json  http profile :3978 + AGENTSSDK_ALLOW_ANONYMOUS
  Bot/
    TicketBotAgent.cs             IAgent.OnTurnAsync：收消息 → 生成回复 → 发送
    TicketBotResponder.cs         命令分发（与 ITurnContext 解耦，便于单测）
    TicketCommandParser.cs        /help、/ticket N、查询工单 N、工单 N
    TicketCardBuilder.cs          生成 Adaptive Card 附件
  Api/
    TicketApiClient.cs            登录 Maintenance.Api 取 JWT，查询工单 / 超时工单
  Proactive/
    ConversationReferenceStore.cs 进程内会话引用存储（按 Conversation.Id）
    IProactiveChannel.cs          ChannelAdapter.ContinueConversationAsync 封装
    TicketTimeoutScanner.cs       扫描超时工单并推送（发送失败可重试）
    TicketTimeoutWorker.cs        BackgroundService + PeriodicTimer
tests/TicketBot.Tests/            33 个单测（无网络）
```

## 3. 本地启动（无需租户）

前置：.NET 10 SDK，本地 `agentsplayground`（0.2.30）。

```powershell
# 终端 1：启动 Maintenance.Api（http://localhost:18080，Development 自带演示账号与 3 条工单）
dotnet run -c Release --project src/Maintenance.Api --launch-profile http

# 终端 2：启动 TicketBot（http://localhost:3978）
dotnet run -c Release --project tools/TicketBot --launch-profile http

# 终端 3：启动 Agents Playground，指向 Bot 的 /api/messages
agentsplayground start -e http://localhost:3978/api/messages -p 56150
```

浏览器打开 `http://127.0.0.1:56150/`，在「Personal Chat」里发消息。

> 关键点：Agents SDK 默认要求入站身份校验。本地 anonymous 模式必须在 `launchSettings.json` 的
> `environmentVariables` 中设置 `AGENTSSDK_ALLOW_ANONYMOUS=true`，否则 Playground 会收到 401。
> 真实 Teams 渠道应去掉该开关并启用 `AddAgentAuthorization`（AppId / 凭据来自 Entra，待租户）。

## 4. 命令与响应

| 输入 | 行为 |
| --- | --- |
| `/help`、`help`、`帮助`、空白 | 返回命令帮助文本 |
| `/ticket 4`、`ticket 4`、`查询工单 4`、`工单 4`（可带 `#`） | 调 18080 查工单，返回 Adaptive Card |
| 其他任意文本 | 原样 `Echo: <文本>` |

工单卡片字段（`TicketCardBuilder`）：

| 元素 | 内容 |
| --- | --- |
| 标题 | `工单 #<id>` + 工单标题 |
| FactSet | 设备（`device`）、状态（`Open`→待处理 / `InProgress`→处理中 / `Closed`→已关闭）、创建时间 |
| 按钮 | 「打开工单」`Action.OpenUrl` → `TicketOpenUrlTemplate`（默认 `http://localhost:5173/?ticket={id}`，打开 Tab 并定位工单，避免直接打开需鉴权的 API JSON） |

查询失败时返回纯文本提示：404 提示「未找到工单」，HTTP 错误提示「请确认 Maintenance.Api 已启动」。

## 5. 主动通知设计（代码 + 单测；真实 proactive 待租户）

链路：**会话引用收集 → 周期扫描 → ContinueConversationAsync 推送**。

1. **保存 ConversationReference**：`TicketBotAgent.OnTurnAsync` 收到消息时把
   `Activity.GetConversationReference()` 存入 `ConversationReferenceStore`（按 `Conversation.Id` 去重）。
2. **超时扫描**：`TicketTimeoutWorker`（`BackgroundService` + `PeriodicTimer`）按
   `Proactive:ScanIntervalMinutes` 周期调用 `TicketTimeoutScanner`。
3. **筛选超时工单**：`TicketApiClient.ListStaleAsync` 分别拉取 `Open` / `InProgress` 两页，
   过滤 `CreatedAt <= now - StaleAfterMinutes`，去重并按创建时间升序。
4. **发送**：`AdapterProactiveChannel` 用 `IChannelAdapter.ContinueConversationAsync` 向每个已知会话推送卡片；
   发送成功用 `{ticketId}|{conversationId}` 去重，失败则移除去重键，下一轮重试。

配置（`appsettings.json` → `TicketBot:Proactive`）：

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `Enabled` | `false` | 本地演示默认关闭，避免自动打扰 |
| `ScanIntervalMinutes` | `5` | 扫描周期 |
| `StaleAfterMinutes` | `60` | 创建超过多久仍未关闭视为超时 |

单元测试（`tests/TicketBot.Tests/TicketTimeoutScannerTests.cs`）覆盖：同一工单同一会话只发一次、
无已知会话时跳过、发送失败后可重试。这些用例不依赖网络（`ITicketReader` / `IProactiveChannel` 均为替身）。

> **待租户**：真实 Teams 主动消息需要 Bot 的 AppId 与可用的渠道凭据（托管身份 / 证书）。
> 当前 `AdapterProactiveChannel` 使用 `AgentClaims.CreateIdentity(..., anonymous: true, ...)`，仅适用于 Playground。

## 6. 本地验证与截图

| 截图 | 内容 |
| --- | --- |
| ![Playground echo](images/bot-playground-echo.png) | 发送 `hello`，返回 `Echo: hello`；右侧日志显示消息 202 / 回复 201 |
| ![Playground 卡片](images/bot-playground-card.png) | 发送 `/ticket 1`，渲染工单卡片（工单 #1 / 空压机异响 / 设备 EQ-001 / 状态 待处理（Open））与「打开工单」按钮 |
| ![Tab 定位](images/teams-tab-ticket-focus.png) | 点击卡片「打开工单」后跳转到 Tab（`?ticket=1`），自动高亮定位工单 #1 |

截图由无头 Edge 实际访问 `http://127.0.0.1:56150` 并操作真实 Bot + 真实 API 生成，未使用占位数据。
Playground 日志中的 `Microsoft 365 Agents Playground -> User Application message 202` 与
`User Application -> Microsoft 365 Agents Playground message 201` 即为端到端往返证据。

## 7. 已知限制

- **会话存储仅进程内**：`ConversationReferenceStore` 与超时去重表都在内存中，重启或多实例会丢失；生产应落 Cosmos DB / SQL / Redis。
- **匿名模式**：`AGENTSSDK_ALLOW_ANONYMOUS=true` 仅供本地 Playground；真实渠道必须启用入站身份校验。
- **演示账号调用 API**：`TicketApiClient` 用 `employee` 账号登录 18080 拿 JWT，仅本地演示；生产应改为托管身份或服务账号。
- **主动通知默认关闭**，且真实推送依赖租户侧凭据，当前只验证了代码与单测。

## 8. 验收对照

| 要求 | 结果 |
| --- | --- |
| .NET 10 web + Microsoft.Agents.Hosting.AspNetCore，Echo Agent + /api/messages :3978 | ✅ Playground `hello` → `Echo: hello` |
| `/help`、`/ticket 4`（或「查询工单 4」）→ 调 18080 查工单 | ✅ 解析器 + 真实 API 实测 |
| Adaptive Card：工单号/标题/设备/状态 + 打开工单按钮（Action.OpenUrl） | ✅ Playground 渲染，按钮可点 |
| 主动通知设计：ConversationReference + ContinueConversationAsync + 超时扫描；代码/测试 | ✅ 代码 + 34 单测；真实 proactive 待租户 |
| 消息扩展 / Copilot 插件模型文档 | ✅ [copilot-plugin-model.md](copilot-plugin-model.md) |
| README、Playground 截图、PR、追踪表；标注真实 Teams/Copilot 待租户 | ✅ 本文 + README + 追踪表 |
