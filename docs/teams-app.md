# Teams Tab：设备维修工单（无租户代码轨）

> 目标：在没有 M365 租户的条件下，把「Teams Tab + React/Fluent UI + 本地 API」先做到可启动、可联调、可打包、可截图。
> 真实侧载（sideload）与 Teams SSO 需要租户与管理员同意，统一标记「待租户」，不伪造结果。

## 1. 边界与现状

| 能力 | 状态 | 说明 |
| --- | --- | --- |
| Teams CLI 3.1.0 | ✅ 已验证 | `teams --version` → 3.1.0；`teams status` → 未登录（无租户） |
| Tab 工程（Vite + React + Fluent UI） | ✅ 可启动 | `teams-app/tab`，`npm run dev` 监听 5173 |
| 登录 + 我的工单列表 | ✅ 本地浏览器实测 | 调 `http://localhost:18080`，截图见第 7 节 |
| API 联调（employee / admin / 401 / 403 / 409 / CORS） | ✅ 本地通过 | 见第 4 节验证记录 |
| manifest + 图标 + 打包脚本 | ✅ 可生成 | `teams-app/package/maintenance-tab.zip` |
| Teams SSO 代码（`@microsoft/teams-js`） | ✅ 代码完成 | `getAuthToken` 已封装；Entra Token 校验与侧载待租户 |
| 真实侧载 / SSO 登录 | ⏸ 待租户 | 需要 Teams 租户、Entra 应用与管理员同意 |

## 2. 工程结构

```
teams-app/
  tab/                          Vite + React + TypeScript + Fluent UI
    src/
      App.tsx                   登录、工单列表、创建、关闭（按角色显示）
      api.ts                    API 客户端与 401/403/409 错误映射
      teamsAuth.ts              Teams SSO（@microsoft/teams-js getAuthToken）
    vite.config.ts              固定 5173 端口
  manifest/
    manifest.json               Teams 应用清单（v1.17）
    icons/color.png             192x192 彩色图标
    icons/outline.png           32x32 单色图标
  package/                      打包输出（不入库）
scripts/
  generate-teams-icons.ps1      生成图标（System.Drawing）
  build-teams-package.ps1       校验 manifest + 生成 zip
```

## 3. 本地启动

前置：.NET 10 SDK、Node.js 22+（CI 使用 Node 24）。

```powershell
# 终端 1：启动 API（http://localhost:18080，Development 自动写演示账号与 3 条工单）
dotnet run -c Release --project src/Maintenance.Api --launch-profile http

# 终端 2：启动 Tab
cd teams-app/tab
npm install
npm run dev
```

浏览器打开 `http://localhost:5173`，使用演示账号：

| 用户名 | 密码 | 角色 | 可用于验证 |
| --- | --- | --- | --- |
| `employee` | `Employee#123` | Employee | 查询 / 创建 / 关闭返回 403 |
| `engineer` | `Engineer#123` | Engineer | 查询 / 更新 |
| `admin` | `Admin#123` | Admin | 关闭工单（重复关闭 409） |

API 地址通过 `VITE_API_BASE_URL` 覆盖（默认 `http://localhost:18080`，见 `.env.example`）。

CORS：`src/Maintenance.Api/appsettings.json` 的 `Cors:AllowedOrigins` 已包含 `http://localhost:5173`，前端跨域直连 API，不经过 Vite 代理。

## 4. API 联调验证记录（本地实测）

| 场景 | 请求 | 结果 |
| --- | --- | --- |
| 未认证访问 | `GET /api/tickets`（无 Token） | 401 |
| 错误密码 | `POST /api/auth/login` | 401 |
| employee 登录 + 创建 | `POST /api/tickets` | 201，返回新工单 |
| employee 列表 | `GET /api/tickets?page=1&pageSize=50` | 200，返回 `items/total` |
| employee 关闭 | `POST /api/tickets/{id}/close` | 403（仅 Admin） |
| admin 关闭 | `POST /api/tickets/{id}/close` | 200，状态 `Closed` |
| 重复关闭 | 再次 `POST .../close` | 409 |
| CORS 预检 | `OPTIONS /api/tickets` + `Origin: http://localhost:5173` | 204，`Access-Control-Allow-Origin: http://localhost:5173` |

前端对上述状态码做了显式提示：401 提示重新登录，403 提示需要 Admin，409 提示工单已关闭。

## 5. Teams 应用模型与打包

`manifest.json` 关键字段：

| 字段 | 值 / 说明 |
| --- | --- |
| `manifestVersion` | `1.17` |
| `id` | 开发占位 GUID，正式侧载前需在开发者门户替换为唯一值 |
| `staticTabs[0]` | 个人范围 Tab，`contentUrl` / `websiteUrl` 指向 `https://localhost:5173/` |
| `permissions` | `["identity"]`，SSO 必需 |
| `webApplicationInfo` | `id` 为 Entra 应用 Client ID，`resource` 为 `api://<client-id>`；当前为占位值 |
| `validDomains` | `["localhost"]`，生产替换为真实域名 |
| `icons` | `icons/color.png`（192x192）+ `icons/outline.png`（32x32） |

生成图标与侧载包：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/generate-teams-icons.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-teams-package.ps1
```

脚本会校验 manifest 必填字段、确认图标存在，并用正斜杠路径写入 zip（Teams 打包要求）。产物：

```
teams-app/package/maintenance-tab.zip
  manifest.json
  icons/color.png
  icons/outline.png
```

> Teams 要求 `contentUrl` 为 HTTPS。本地真实侧载需要用开发隧道把 5173 映射成 HTTPS 域名，并把该域名写入 `contentUrl` / `validDomains`；这一步属于「待租户」。

## 6. Teams SSO（代码完成，集成待租户）

前端代码在 `teams-app/tab/src/teamsAuth.ts`：

```ts
import { app, authentication } from '@microsoft/teams-js';

export async function getTeamsSsoToken(): Promise<string> {
  await app.initialize();
  return authentication.getAuthToken();
}
```

本地浏览器中 `isRunningInTeams()` 为 false，不显示 SSO 按钮，避免伪造登录；在 Teams 宿主中会显示「使用 Teams SSO 获取 Token」。

租户就绪后需要完成（当前未执行）：

1. Entra 应用（与 manifest `webApplicationInfo.id` 同一个 Client ID）：
   - 「公开 API」添加 scope `access_as_user`，Application ID URI 为 `api://<client-id>`。
   - 预授权 Teams 客户端：桌面/移动端 `1fec8e78-bce4-4aaf-ab1b-5451cc387264`，Web 端 `5e3ce6c0-2b1f-4285-8d4b-75ee78787346`（以官方文档为准）。
   - 添加 Teams SSO 所需的重定向 URI（以官方文档为准），并授予管理员同意。
2. manifest：把 `webApplicationInfo.id` 替换为真实 Client ID，`resource` 改为 `api://<client-id>`；`validDomains` 加入隧道域名。
3. 后端：新增 Entra JWT 校验（Authority / Audience / scope `access_as_user`），把 SSO Token 换成现有 API 的授权上下文。
4. 用开发隧道提供 HTTPS Tab 地址，`teams app` 上传 manifest 完成侧载，录屏留证。

## 7. 本地验证与截图

| 截图 | 内容 |
| --- | --- |
| ![登录页](images/teams-tab-login.png) | 用户名 / 密码登录，演示账号一键填充 |
| ![employee 视图](images/teams-tab-employee.png) | employee 登录后创建工单 #4，列表显示真实 API 数据与「已创建」提示 |
| ![admin 视图](images/teams-tab-admin.png) | admin 登录后可看到「操作 / 关闭」列，已关闭工单按钮禁用 |

截图由无头 Edge 实际访问 `http://localhost:5173` 并操作真实 API 生成，未使用占位数据。

### 7.1 深链定位（`?ticket=`）

Bot 卡片的「打开工单」按钮指向 `http://localhost:5173/?ticket={id}`。Tab 读取 `?ticket=` 参数，
在第一页列表加载完成后**高亮并滚动定位**该工单，并提示「来自 Bot 卡片：已定位到工单 #N」。

![Bot 卡片跳转定位](images/teams-tab-ticket-focus.png)

> 这样点击卡片不会再打开需要鉴权的 API JSON（旧实现会返回 401）。若目标工单不在当前列表，提示「当前列表未包含工单 #N」。

## 8. Agents Playground 的定位

已确认 `agentsplayground`（0.2.30）是 **Bot / Agent 调试工具**：

- 启动参数为 `--app-endpoint http://localhost:3978/api/messages`，目标是 Bot 消息端点；
- 传输层为 `directline` / `directengine`，面向对话机器人；
- 它 **不是 Tab 宿主**，不能用来预览本仓库的静态 Tab 页面。

Tab 的本地预览直接用浏览器访问 `http://localhost:5173`；真实 Teams 宿主预览需要租户侧载。

## 9. 已知限制

- 无租户：不能完成真实侧载、Teams SSO 登录、Entra Token 校验与管理员同意，相关步骤统一标记「待租户」。
- 前端登录使用 API 现有的用户名 / 密码 + JWT；Teams SSO 只实现了「获取 Token」的一半链路。
- manifest 中的 `id`、`webApplicationInfo` 与 `validDomains` 为开发占位值，侧载前必须替换。
- 打包脚本做的是结构校验，不等同于 Teams 开发者门户的完整 schema / 语义校验。

## 10. 验收对照

| 要求 | 结果 |
| --- | --- |
| 验证 Teams CLI 3.1.0 | ✅ `teams --version` 3.1.0 |
| 建 teams-app/tab 工程，可启动 | ✅ Vite + React + Fluent UI，`npm run dev` 可用 |
| 登录框 + 我的工单列表调 18080 | ✅ 浏览器截图 + 真实数据 |
| employee 查询/创建、admin 关闭、401/403/409、CORS 5173 | ✅ 第 4 节联调记录 |
| manifest + 图标 + package.zip | ✅ `scripts/build-teams-package.ps1` 生成 3 文件 zip |
| SSO 代码 + Entra 文档 | ✅ 代码完成；租户侧配置与校验待租户 |
| 截图 + docs/teams-app.md + Agents Playground 定位 | ✅ 本文 |
| 真实侧载与 SSO | ⏸ 待租户 |
