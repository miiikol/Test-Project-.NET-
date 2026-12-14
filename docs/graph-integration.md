# Microsoft Graph 集成（无租户代码轨）

> 目标：在没有 M365 / Entra 租户的前提下，把「工单创建 → 邮件 + 日历」的 Graph 集成先落到可测试、可开关、可审计的代码轨道。
> 真实发信 / 建日程需要租户，租户就绪后按第 8 节验收，结果不得伪造。

## 1. 边界与原则

| 项目 | 当前状态 |
| --- | --- |
| Graph SDK 接入（`Microsoft.Graph` 6.12.0 + `Azure.Identity`） | ✅ 已完成 |
| `GraphServiceClient` 封装为接口 | ✅ `IGraphNotificationService` |
| 邮件 / 日历实现 | ✅ 代码完成，用 fake handler 覆盖 |
| 真实邮件 / 日历调用 | ⏸ 待租户（Application 权限 + 管理员同意） |
| 默认行为 | `Graph:Enabled=false`，NoOp 实现，不发起任何网络请求 |

设计原则：

- **默认关闭**：没有配置 Graph 时，工单创建路径与之前完全一致。
- **失败降级**：通知是尽力而为，Graph 失败只记 Warning，不影响工单创建结果。
- **可测试**：所有 Graph 调用都通过 `HttpClient`，测试注入 fake `HttpMessageHandler`，不需要租户或用户。

## 2. 代码结构

```
src/Maintenance.Api/Graph/
  GraphOptions.cs                 配置与必填校验
  IGraphNotificationService.cs    通知接口
  NoOpGraphNotificationService.cs Graph:Enabled=false 时的空实现
  GraphNotificationService.cs     sendMail + events 实现
  RetryAfterHandler.cs            429 / 503 重试管道
  GraphEventReader.cs             $select + @odata.nextLink 分页封装
  GraphBatchReader.cs             POST /$batch 批量请求封装
  GraphSubscriptionService.cs     订阅创建 / 续订
  NoOpGraphSubscriptionService.cs 订阅空实现
  GraphNotificationDeduplicator.cs 通知去重
  GraphBearerTokenHandler.cs      原始 REST 请求的 Bearer 令牌
  GraphHttpClient.cs              共享 Graph HTTP 管道
src/Maintenance.Api/Endpoints/
  GraphWebhookEndpoints.cs        validationToken + clientState 校验 + 去重
```

工单创建钩子在 `TicketEndpoints.CreateTicket`：保存工单后调用 `NotifyTicketCreatedAsync`，异常被捕获并记录日志，HTTP 仍返回 201。

## 3. 配置

`appsettings.json` 默认值：

```json
"Graph": {
  "Enabled": false,
  "TenantId": "",
  "ClientId": "",
  "ClientSecret": "",
  "MailSenderUserId": "",
  "MailRecipient": "",
  "CalendarUserId": "",
  "TimeZoneId": "China Standard Time",
  "EventDurationMinutes": 30,
  "WebhookUrl": "",
  "WebhookClientState": "",
  "SubscriptionMinutes": 60,
  "SubscriptionRenewCheckMinutes": 5,
  "MaxSubscriptions": 1,
  "SubscriptionChangeTypes": [ "created", "updated" ],
  "Scopes": [ "https://graph.microsoft.com/.default" ]
}
```

| 配置键 | 说明 |
| --- | --- |
| `Enabled` | 总开关，默认 `false` |
| `TenantId` / `ClientId` / `ClientSecret` | Entra 应用凭据，只放环境变量或密钥管理 |
| `MailSenderUserId` | 发件用户（UPN 或 object id），调用 `/users/{id}/sendMail` |
| `MailRecipient` | 工单通知收件人 |
| `CalendarUserId` | 日历所属用户，留空复用 `MailSenderUserId` |
| `TimeZoneId` | Graph 日历时区，国内用 `China Standard Time` |
| `EventDurationMinutes` | 日历事件时长，默认 30 分钟 |
| `WebhookUrl` | 变更通知回调地址，必须是公网 HTTPS |
| `WebhookClientState` | 订阅与通知共用的校验串，生产必须为非空随机值 |
| `SubscriptionMinutes` | 订阅有效期（分钟） |
| `SubscriptionRenewCheckMinutes` | 订阅续订检查间隔（分钟），默认 5 |
| `MaxSubscriptions` | 进程内允许的最大订阅数 |
| `SubscriptionChangeTypes` | 订阅的变更类型，默认 `created,updated` |

启用时（`Graph:Enabled=true`）启动校验会检查上述必填项（含 `WebhookUrl`、`WebhookClientState`），缺失直接启动失败，避免上线后才发现配置为空。

环境变量写法：

```powershell
$env:Graph__Enabled = "true"
$env:Graph__TenantId = "<tenant-id>"
$env:Graph__ClientId = "<client-id>"
$env:Graph__ClientSecret = "<client-secret>"
$env:Graph__MailSenderUserId = "facility@contoso.onmicrosoft.com"
$env:Graph__MailRecipient = "ops@contoso.onmicrosoft.com"
$env:Graph__CalendarUserId = "facility@contoso.onmicrosoft.com"
```

## 4. 重试策略

`RetryAfterHandler` 只对 **429 / 503** 重试：

1. 优先使用响应头 `Retry-After`（秒数或 HTTP 日期）。
2. 缺失时按指数退避：1s、2s、4s……（默认最多重试 2 次）。
3. 单次等待上限 30 秒，避免请求被无限挂起。
4. 重试前缓冲请求体并克隆请求，保证 POST body 可重发。

## 5. 分页与字段选择

`GraphEventReader.GetUpcomingEventsAsync` 演示 Graph 列表读取的最小封装：

- 显式 `$select=subject,start,end`，避免返回整页大字段。
- 使用 `$top` 控制页大小，`$orderby=start/dateTime` 排序。
- 跟随 `@odata.nextLink` 直到没有下一页。

## 6. 变更订阅与 Webhook

启动时（`Graph:Enabled=true`）由 `GraphSubscriptionHostedService` 创建并按周期续订事件订阅：

- 首轮立即执行，之后每 `SubscriptionRenewCheckMinutes`（默认 5 分钟）检查一次，避免默认 60 分钟有效期到期后通知中断。
- `POST /subscriptions`：`changeType`、`notificationUrl`、`resource`、`expirationDateTime`、`clientState`。
- `PATCH /subscriptions/{id}`：临近到期（10 分钟内）时续订。
- 单轮失败只记 Warning，不中断后台任务，下一轮自动重试。
- 订阅仅保存在进程内，重启后重新创建；多实例部署需改为持久化（见第 10 节）。

`POST /api/graph/webhook`：

- 带 `validationToken` 查询参数：原样返回纯文本，状态 200，供 Graph 订阅校验。
- `WebhookClientState` 为空时 **fail-closed**：返回 503，拒绝处理无法校验来源的通知。
- 正常通知：逐条校验 `clientState`，不匹配返回 401。
- 去重 key 为 `subscriptionId|changeType|resource|id`（`id` 优先取通知 `id`，缺失时取 `resourceData.id`），同一 key 在 TTL 内重复到达时直接跳过，不交给处理器。
- 非法 JSON 返回 400；无 body 返回 202。

> 已知限制：订阅与去重状态都只在进程内。多实例部署需要改为数据库 / 分布式缓存持久化，否则各实例会各自建订阅、各自去重。
> 已知限制：`IGraphChangeNotificationHandler` 默认注册 `NoOpGraphChangeNotificationHandler`，webhook 只做校验与去重，业务处理（如按事件更新工单）需要替换该注册后才有实际动作。

## 7. 批量请求

`GraphBatchReader` 封装 `POST /$batch`：

```csharp
var responses = await batchReader.SendAsync(
[
    new GraphBatchRequest("1", "GET", "/users?$select=id,displayName&$top=1"),
    new GraphBatchRequest("2", "GET", "/users/missing"),
]);
```

- 请求体为 `{"requests":[{"id","method","url"}]}`。
- 响应按 `id` 返回 `status` 与 `body`，单个子请求失败不会让整个批次失败。

## 8. 测试覆盖（无租户）

| 测试文件 | 场景 |
| --- | --- |
| `GraphNotificationServiceTests` | 邮件 URL / 收件人 / 主题；日历 URL / 时区 |
| `RetryAfterHandlerTests` | 429 后成功、503 指数退避、重试耗尽、非瞬时状态不重试 |
| `GraphEventReaderTests` | `$select` / `$top` / `$orderby` 查询参数与两页分页 |
| `GraphBatchReaderTests` | `$batch` 请求体结构与响应解析 |
| `GraphSubscriptionServiceTests` | 订阅创建 / 续订 / 上限 / 必填校验 |
| `GraphSubscriptionHostedServiceTests` | 周期续订多轮执行、单轮失败后自动重试 |
| `GraphNotificationDeduplicatorTests` | TTL 内去重、不同 key、过期后重新接受 |
| `GraphWebhookTests` | validationToken 原样返回、未配置 clientState 返回 503、clientState 不匹配 401、重复通知只处理一次、不同 resourceData.id 分别处理、非法 JSON 400 |
| `TicketNotificationTests` | 默认注册 NoOp；通知抛异常时工单仍创建成功 |

```powershell
dotnet test tests/Maintenance.Api.Tests
dotnet test tests/GraphDemo.Tests
```

## 9. 权限与租户就绪后的验收

Application 权限（需要管理员同意）：

| 权限 | 用途 |
| --- | --- |
| `Mail.Send` | `/users/{id}/sendMail` |
| `Calendars.ReadWrite` | `/users/{id}/events`、`POST /subscriptions`（events 资源） |
| `User.Read.All` | 按 UPN / object id 解析用户（可选，视发件人配置方式） |
| `Sites.Selected` | SharePoint 归档站点（仅授予指定站点，详见 [sharepoint-archive.md](sharepoint-archive.md)） |

租户就绪后的验收步骤：

1. 注册 Entra 应用，创建客户端密钥，授予上表 Application 权限并点击「代表组织授予管理员同意」。
2. 确认 `MailSenderUserId` 是租户内真实邮箱，且已开通 Exchange Online 邮箱。
3. 用环境变量配置 `Graph__*` 并设置 `Graph__Enabled=true`，启动 API。
4. 登录后 `POST /api/tickets` 创建工单。
5. 检查发件人「已发送邮件」与收件人收件箱；检查日历出现对应事件。
6. 截图 / 录屏留档，更新 [m365-setup.md](m365-setup.md) 追踪表状态。

> 无租户时不要把 mock 测试结果当作真实调用证据；真实邮件、日历与截图统一标记「待租户」。

## 10. 常见问题

- **`China Standard Time` 报错**：Graph 要求 Windows 时区 ID，不是 `Asia/Shanghai`；如需跨平台可用 `China Standard Time` 的等价映射。
- **sendMail 请求体大小写**：SDK 6.12 顶层序列化为 `Message` / `SaveToSentItems`，Graph 服务端可接受，测试按大小写不敏感断言。
- **403 / 401**：优先检查应用权限是否已授予管理员同意，其次检查发件人是否拥有效邮箱。
- **429 频繁**：Graph 对每租户有限流，保留 `RetryAfterHandler` 并避免在循环中高频创建事件。
