# M365 / Teams 开发环境与租户路线

> 目标：为 Maintenance.Api 的 M365 扩展（Teams 应用 / Microsoft Graph 集成）准备可执行的开发环境。
> 当前前提：**只有个人 Microsoft 账号**，没有 M365 租户，也没有方便使用的信用卡。

## 1. 资格核对与路线结论

| 方案 | 结论 | 依据 |
| --- | --- | --- |
| Microsoft 365 开发者计划（E5 sandbox） | ❌ 当前不可用 | 2026 版要求资格路径（Visual Studio Professional/Enterprise、ISV Success/合作伙伴、Premier/Unified Support）并绑定有效账单账户；官方说明账单验证无法绕过 |
| 用个人 Microsoft 账号做 Teams 开发 | ❌ 不支持 | 官方 Teams 开发前提明确写明：Microsoft 365 personal account can't be used |
| 学校 / 公司 M365 租户 | ⏸ 最优后续路线 | 应用注册、管理员同意、Teams 侧载、Graph 全量可用；需要管理员配合 |
| Azure for Students | ⏸ 次优后续路线 | 学术验证、无需信用卡；可得 Entra 租户，能练应用注册、client credentials `/users`、delegated `/me`；但没有 Exchange/Teams 许可 |
| 本地 Agents Playground | ✅ 立即可用 | 官方明确不需要 M365 租户、Azure 订阅或应用注册 |

**当前决策：本地优先。**

先落地不依赖租户的工具链、环境核对与权限设计；所有需要租户的实测项统一标记「待租户」，不编造截图或调用输出。

## 2. 环境核对表

| 项目 | 要求 | 本机状态 |
| --- | --- | --- |
| 操作系统 | Windows 10/11 | Windows NT 10.0.26300.0 ✅ |
| .NET SDK | 10.0.x | 10.0.404 ✅ |
| Node.js | 官方推荐 20/22 LTS | v24.11.0 ⚠️ 可运行；租户相关 CLI 步骤建议切到 22（本机 nvm 暂无 22） |
| npm | 10+ | 11.6.1 ✅ |
| Agents Playground | `@microsoft/m365agentsplayground` | 0.2.30 ✅ |
| Agents Toolkit CLI | `@microsoft/m365agentstoolkit-cli`（命令 `atk`，兼容别名 `teamsapp`） | 1.1.19 ✅ |
| Graph Explorer | 浏览器访问 | 个人账号仅能验证 `/me` 基础资料 ⚠️ |
| Teams 自定义应用上传 | M365 账号 + 管理员开启开关 | ❌ 待租户 |

### 2.1 已执行的验证命令

```powershell
node -v                 # v24.11.0
npm -v                  # 11.6.1
agentsplayground --version   # 0.2.30
agentsplayground --help      # 输出 teamsapptester start 帮助
atk --version           # 1.1.19
atk auth --help         # 有 login / list / logout，登录命令为 atk auth login
```

### 2.2 `atk doctor` 结果

```text
(√) Done: Node.js version (v24.11.0) is installed.
(‼) Warning: Cannot find Azure Functions Core Tools.
(‼) Warning: Cannot find local Certificate.
(×) platform_broker_error / ApiContractViolation
```

`doctor` 会触发登录/原生 broker；当前既没有 M365 租户，Node 24 也不在官方推荐区间，因此出现 `platform_broker_error` 属于预期阻塞，不代表环境损坏。租户相关步骤前建议用 nvm 安装并使用 Node 22。

## 3. 待租户后：注册 Maintenance-M365 应用

> 以下参数已确定，但没有租户无法执行，状态保持「待租户」。

| 配置项 | 值 |
| --- | --- |
| 应用名称 | Maintenance-M365 |
| 支持的账户类型 | 仅此组织目录中的账户（单租户） |
| 重定向 URI | `http://localhost` |
| 公共客户端流 | 启用（Allow public client flows） |
| 客户端密钥 | 创建后存入环境变量 / 密钥管理，禁止提交仓库 |
| Delegated 权限 | `User.Read`、`Mail.Read` |
| Application 权限 | `User.Read.All` |
| 管理员同意 | 对 Application 权限必须授予 |

执行顺序（Entra 管理中心）：

1. Entra ID → 应用注册 → 新注册，选择「仅此组织目录中的账户」。
2. 身份验证 → 添加平台「移动和桌面应用程序」，重定向 URI 填 `http://localhost`，启用公共客户端流。
3. 证书和密码 → 新建客户端密码，立即复制保存。
4. API 权限 → Microsoft Graph → 添加 `User.Read`、`Mail.Read`（委托）与 `User.Read.All`（应用）。
5. 代表组织授予管理员同意。
6. 记录 Tenant ID 与 Client ID，写入本地环境变量（不要提交）。

## 4. 待租户后的 Graph 实测清单

| 项目 | 状态 | 说明 |
| --- | --- | --- |
| Graph Explorer `GET /me` | ⏸ 待租户 | 个人账号只能看基础资料，不作为交付证据 |
| Graph Explorer `GET /users` | ⏸ 待租户 | 需要租户与 `User.Read.All` |
| Graph Explorer `GET /me/messages` | ⏸ 待租户 | 需要 Exchange 邮箱与 `Mail.Read` |
| MSAL delegated 流程 | ⏸ 待租户 | 代码骨架见 [graph-permissions.md](graph-permissions.md) |
| client credentials `/users` | ⏸ 待租户 | 需要应用权限与管理员同意 |
| `atk auth login` | ⏸ 待租户 | 当前无租户，且 Node 24 下出现 broker 错误 |
| Teams 侧载开关 | ⏸ 待租户 | 需管理员在 Teams 管理中心开启自定义应用上传 |

## 5. 追踪表

| 序号 | 任务 | 状态 | 证据 / 备注 |
| --- | --- | --- | --- |
| 1 | 核对 M365 开发者计划资格，确定租户路线 | ✅ | 本文第 1 节 |
| 2 | 装 Teams CLI（Agents Toolkit CLI） | ✅ | `atk --version` = 1.1.19 |
| 3 | 装 Agents Playground | ✅ | `agentsplayground --version` = 0.2.30 |
| 4 | 环境核对表 `docs/m365-setup.md` | ✅ | 本文件 |
| 5 | 注册 Maintenance-M365 应用 | ⏸ 待租户 | 参数见第 3 节 |
| 6 | 获取 Client ID / Tenant ID | ⏸ 待租户 | 依赖第 5 项 |
| 7 | Graph Explorer 跑 `/me`、`/users`、`/me/messages` | ⏸ 待租户 | 依赖第 6 项 |
| 8 | 写 MSAL delegated 流程 | ⏸ 待租户 | 流程与代码见 graph-permissions.md |
| 9 | client credentials 跑 `/users` | ⏸ 待租户 | 依赖第 6 项 |
| 10 | `atk auth login` + 侧载开关确认 | ⏸ 待租户 | 依赖第 6 项 |
| 11 | `docs/graph-permissions.md` | ✅ | 已提交 |
| 12 | README 章节 + PR | ✅ | README「Microsoft 365 / Teams 集成」 |

## 6. 安全注意

- 客户端密钥只放环境变量或本机密钥管理，`.env` 已被 `.gitignore` 忽略。
- 使用最小权限：先 `User.Read`，需要邮件再加 `Mail.Read`，需要后台遍历用户才加 `User.Read.All`。
- Application 权限必须管理员同意，且客户端密钥泄露后可代表应用访问全租户数据，务必及时轮换。
- 个人 Microsoft 账号无法替代 M365 开发租户，不要尝试用个人账号绕过管理员同意。
