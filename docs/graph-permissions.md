# Microsoft Graph 权限与调用方式

> 本文用于说明 delegated 与 application 两种授权方式的差异，以及 Maintenance.Api 后续接入 Graph 时需要的权限。
> 当前没有 M365/Entra 租户，文中的调用结果与截图均为「待租户」，示例代码仅作流程说明，未在本仓库实测。

## 1. Delegated vs Application

| 维度 | Delegated（委托） | Application（应用） |
| --- | --- | --- |
| 是否代表用户 | 是 | 否 |
| 获取令牌 | 用户登录（授权码 / 设备码） | client credentials（客户端密钥或证书） |
| 典型场景 | `/me`、`/me/messages` | `/users`、后台同步任务 |
| 权限示例 | `User.Read`、`Mail.Read` | `User.Read.All` |
| 管理员同意 | 视权限与租户策略 | 通常必须 |
| 令牌缓存 | 按用户 | 按应用 |

## 2. 本项目计划使用的权限

| 场景 | 端点 | 权限 | 类型 | 管理员同意 | 备注 |
| --- | --- | --- | --- | --- | --- |
| 当前登录用户资料 | `GET /me` | `User.Read` | Delegated | 否 | 个人账号也能返回基础资料 |
| 租户用户列表 | `GET /users` | `User.Read.All` | Application | 是 | 需要租户 |
| 当前用户邮件 | `GET /me/messages` | `Mail.Read` | Delegated | 通常否，租户可禁用用户同意 | 需要 Exchange 邮箱 |
| 后台读取指定用户邮件 | `GET /users/{id}/messages` | `Mail.Read` | Application | 是 | 需要 Exchange 许可 |
| 工单通知邮件 | `POST /users/{id}/sendMail` | `Mail.Send` | Application | 是 | 需要 Exchange 邮箱；本项目默认关闭 |
| 工单日历事件 | `POST /users/{id}/events` | `Calendars.ReadWrite` | Application | 是 | 时区使用 `China Standard Time` |
| 变更通知订阅 | `POST /subscriptions`、`PATCH /subscriptions/{id}` | `Calendars.ReadWrite`（events 资源） | Application | 是 | 订阅与续订；clientState 必填 |
| SharePoint 归档 | `/sites/{id}`、`/drives/{id}`、`/lists/{id}/items` | `Sites.Selected` | Application | 是 | 仅授予指定站点，避免 Sites.ReadWrite.All |
| 站点级权限授予 | `POST /sites/{id}/permissions` | `Sites.FullControl.All`（由管理员执行一次） | Application | 是 | 用于把应用授权到目标站点 |

## 3. 应用注册参数（Maintenance-M365）

| 配置项 | 值 |
| --- | --- |
| 账户类型 | 单租户（仅此组织目录） |
| 重定向 URI | `http://localhost` |
| 公共客户端流 | 启用 |
| 客户端密钥 | 环境变量保存，禁止提交 |
| Delegated 权限 | `User.Read`、`Mail.Read` |
| Application 权限 | `User.Read.All`、`Mail.Send`、`Calendars.ReadWrite`、`Sites.Selected` |

## 4. Delegated 流程（MSAL.NET 示例，未实测）

```csharp
using Microsoft.Identity.Client;

var app = PublicClientApplicationBuilder
    .Create(clientId)
    .WithTenantId(tenantId)
    .WithRedirectUri("http://localhost")
    .Build();

var result = await app
    .AcquireTokenInteractive(new[] { "User.Read", "Mail.Read" })
    .ExecuteAsync();

using var http = new HttpClient();
http.DefaultRequestHeaders.Authorization =
    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", result.AccessToken);

var me = await http.GetStringAsync("https://graph.microsoft.com/v1.0/me");
```

要点：

- 单租户应用必须用租户 ID 构建，不能用 `common`。
- 交互式登录会打开系统浏览器；无浏览器/远程环境可改用设备码流程。
- 委托令牌的权限是「用户已有权限 ∩ 应用请求权限」，用户无邮箱时 `/me/messages` 仍会失败。

## 5. Client credentials 流程（MSAL.NET 示例，未实测）

```csharp
using Microsoft.Identity.Client;

var app = ConfidentialClientApplicationBuilder
    .Create(clientId)
    .WithClientSecret(clientSecret)
    .WithTenantId(tenantId)
    .Build();

var result = await app
    .AcquireTokenForClient(new[] { "https://graph.microsoft.com/.default" })
    .ExecuteAsync();

using var http = new HttpClient();
http.DefaultRequestHeaders.Authorization =
    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", result.AccessToken);

var users = await http.GetStringAsync("https://graph.microsoft.com/v1.0/users?$top=5");
```

要点：

- `.default` 会把应用已获管理员同意的 Application 权限全部放进令牌。
- 没有管理员同意时调用会返回 403。
- 应用令牌没有「当前用户」，`/me` 不可用。

## 6. 待租户后的执行步骤

1. 完成 [m365-setup.md](m365-setup.md) 第 3 节的应用注册并授予管理员同意。
2. Graph Explorer 登录租户账号，依次验证：
   - `GET https://graph.microsoft.com/v1.0/me`
   - `GET https://graph.microsoft.com/v1.0/users?$top=5`
   - `GET https://graph.microsoft.com/v1.0/me/messages?$top=5`
3. 记录每次请求的权限、状态码与响应摘要，补入追踪表。
4. 再运行第 4、5 节的代码，补 delegated 与 application 两条链路的实测输出。

## 7. 常见坑

- **个人 Microsoft 账号不能用于 Teams 应用开发**，也不能替代租户做管理员同意。
- **Application 权限必须管理员同意**，只添加权限不授权会得到 403。
- **客户端密钥会过期**，上线前设置轮换与到期提醒；泄漏后立即删除并重建。
- **最小权限**：只加当前场景需要的权限，`Mail.Read` 能读全邮箱，慎用。
- **SharePoint 最小权限**：优先 `Sites.Selected` 并授予到具体站点，不要用 `Sites.ReadWrite.All`；详见 [sharepoint-archive.md](sharepoint-archive.md)。
- **订阅校验**：创建订阅时必须设置 `clientState`，webhook 端逐条校验并去重，不能只回显 validationToken。
- **单租户 vs 多租户**：练习项目用单租户即可，避免跨租户同意与验证成本。
