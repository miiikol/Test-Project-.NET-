# Microsoft 365 Copilot 扩展模型：声明式 Agent / 技能 / MCP / 连接器

> 本文是「概念与选型」文档，用于解释 2026 年 Microsoft 365 Copilot 的扩展模型，并说明本仓库的
> `tools/TicketBot`（自定义引擎 Agent）在整套模型中的位置。
> 与租户无关的代码在本地已跑通；需要 M365 Copilot 许可 / 租户的集成项统一标记「待租户」，不伪造结果。

## 1. 两条扩展路线

| 路线 | 含义 | 谁提供编排 / 模型 | 典型载体 |
| --- | --- | --- | --- |
| **In-product（构建插件）** | 在 Microsoft 365 Copilot 里增加能力 | Copilot 自己的编排与模型 | 声明式 agent + 技能 / MCP / 连接器 / 动作 |
| **Build Copilot into your app** | 在自己的应用里用 Copilot / Agent 能力 | 自带的编排与模型 | 自定义引擎 agent（Copilot Studio 或 pro-code SDK，如 Microsoft Agents SDK） |

本仓库的 `tools/TicketBot` 属于**第二条路线（自定义引擎 agent）**：自己托管、自己写 `IAgent`、
自己暴露 `/api/messages`。它**不是**声明式 agent，不会自动出现在 M365 Copilot 的应用目录里。

## 2. 2026 年术语（重要变化）

2026 年 11 月起，微软重新定义了几个词，容易混淆，先对齐：

- **Plugin（插件）**：一个**可安装的包**，把完成某项工作所需的 **skills、tools（MCP server / connector）
  和可选的 agents** 打包成一个单元，供用户查找、安装、分享与管理。
- **API plugin / MCP plugin**：不再是独立物种，而是**声明式 agent 内部的动作（action）**，
  例如「关闭工单」这个函数 / 工具。**只有包含它的那个 agent 能用**。
- **Skill（技能）**：一份**可复用的任务说明**，打包在一个包含 `SKILL.md` 的目录里；
  2026 年 11 月 GA，可由用户选择或 Copilot 自动选用，随插件包分发（manifest 1.9 通过 `agent_skills` 引用）。

## 3. 组件一览

| 组件 | 作用 | 关键点 |
| --- | --- | --- |
| **声明式 Agent（Declarative agent）** | 定义「目标 + 指令 + 知识 + 动作」，复用 Copilot 的编排与模型 | 最常见；manifest 驱动；可作为一个插件的组成部分 |
| **技能（Skill）** | 教会 Copilot 一个可复用的任务做法 | 目录 + `SKILL.md`；manifest 1.9 `agent_skills` |
| **API plugin（动作）** | 用 OpenAPI 描述外部 REST API，让 agent 调用 | 定义在 Teams / M365 应用包内，与声明式 agent 一起 |
| **MCP plugin（动作）** | 通过 Model Context Protocol 连接远端 MCP server | 支持流式大内容；MCP app 可内联渲染 UI 组件 |
| **Copilot 连接器（connector）** | 把外部内容同步进 Microsoft Graph 语义索引，或经 MCP 实时联邦获取 | 解决「缺内容」；`wiqd plugin add connector` 加远端连接器 |
| **自定义引擎 Agent** | 自带编排 / 模型，完全定制 | 需自托管、自担安全合规；Copilot Studio 或 Agents SDK |

选型口诀：**缺聚焦 → 声明式 agent；缺方法 → 技能；缺内容 → 连接器；缺「能动手」→ API / MCP 动作。**
插件包负责把它们捆起来做安装与治理。

## 4. Work IQ Dev Tools（WIQD）

**WIQD = Work IQ Dev Tools**，是微软为「声明式 agent + 插件」推荐的 **pro-code 脚手架与命令行**，
提供源码受控的项目和命令式生命周期。常见命令（以官方命令参考为准）：

| 命令 | 作用 |
| --- | --- |
| `wiqd agent add action ...` | 给声明式 agent 项目加一个 OpenAPI 或远端 MCP 动作 |
| `wiqd agent add action --mcp-server-url <url>` | 以 MCP server 形式加入动作，并按需配置鉴权 |
| `wiqd agent validate --mode source` | 对源码做离线校验（不保证运行时 / 端点可达 / 鉴权正确） |
| `wiqd agent validate`（默认 `--mode package`） | 上传已有 zip 做包级校验，可能需要登录 |
| `wiqd agent package --env <env>` | 解析包身份并打包 |
| `wiqd plugin validate` | 校验插件项目（含声明式 agent 制品） |
| `wiqd plugin add connector` | 给**独立插件项目**加远端 connector（不是给 agent 加动作） |

> 注意：WIQD **不面向自定义引擎 agent**。像 `tools/TicketBot` 这种自带编排的 agent，走的是
> Microsoft Agents SDK，而不是 WIQD 的声明式项目。

## 5. API plugin 仅作历史背景

早期「给 Copilot 加动作」主要靠两类东西：**API plugin**（OpenAPI + `ai-plugin.json`）和
**Teams 消息扩展（message extension）**。那时的 API plugin 被当作相对独立的扩展单元。

2026 年重新定义后，API plugin 已收敛为**声明式 agent 的一个动作**，不再单独存在；
Power Platform connector 与 API plugin 都能调用同一份 OpenAPI，但前者服务于 Power Platform /
Copilot Studio，后者定义在 Teams / M365 应用包里配合声明式 agent。**本仓库不采用这条历史路线**，
而是用自定义引擎 agent 直接持有 `IAgent` 逻辑。

## 6. 与本仓库的映射

| 模型组件 | 本仓库现状 | 若接入 M365 Copilot（待租户） |
| --- | --- | --- |
| 自定义引擎 agent | ✅ `tools/TicketBot`（Agents SDK，`/api/messages`） | 保持自托管，注册到 Teams / Copilot 渠道 |
| 声明式 agent | ➖ 未做 | 新建「设备维修助手」，指令描述工单查询 / 关闭话术 |
| 技能（`SKILL.md`） | ➖ 未做 | 写「按工单号查询并格式化」的可复用步骤 |
| API plugin（动作） | ✅ 动作背后的 API 已存在（`GET /api/tickets/{id}`、`POST /api/tickets/{id}/close`） | 用 OpenAPI 描述这两个端点，作为声明式 agent 的动作 |
| MCP plugin（动作） | ➖ 未做 | 把上述 REST 封装成远端 MCP server，`wiqd agent add action --mcp-server-url` |
| Copilot 连接器 | ➖ 未做 | 把历史工单 / SharePoint 归档同步进 Graph 语义索引 |

已有的 API 端点天然适合做「动作」：

| 端点 | 可作为 | 说明 |
| --- | --- | --- |
| `GET /api/tickets/{id}` | 查询动作 | 返回工单号 / 标题 / 设备 / 状态 |
| `GET /api/tickets?status=&page=` | 查询动作 | 分页筛选 |
| `POST /api/tickets/{id}/close` | 关闭动作 | 需 Admin 权限，接 Copilot 时用 OAuth 承载用户身份 |

## 7. 待租户项

以下都需要 M365 租户 / Copilot 许可与管理员同意，当前不执行、不伪造：

1. 创建声明式 agent 并打包发布到组织目录或 Microsoft Marketplace。
2. 为 API plugin 配置 Entra OAuth（`access_as_user`）与管理员同意。
3. 把 REST 封装为远端 MCP server 并接入 agent。
4. 用 Copilot 连接器同步外部工单数据进 Graph 语义索引。
5. 在真实 Teams / M365 Copilot 中验证 agent 的对话与动作调用。

## 8. 参考

- [MCP and API plugins for declarative agents](https://learn.microsoft.com/en-us/microsoft-365/copilot/extensibility/overview-plugins)
- [Declarative agents for Microsoft 365 Copilot](https://learn.microsoft.com/en-us/microsoft-365/copilot/extensibility/overview-declarative-agent)
- [Compare declarative and custom engine agents](https://learn.microsoft.com/en-us/microsoft-365/copilot/extensibility/agents-overview)
- [Microsoft 365 Copilot Extensibility FAQ](https://learn.microsoft.com/en-us/microsoft-365/copilot/extensibility/faq)
- [Bring your plugin to Microsoft Copilot with Work IQ Developer Tools (WIQD)](https://devblogs.microsoft.com/microsoft365dev/bring-your-plugin-to-microsoft-copilot-with-wiqd/)
- [Build a plugin for a declarative agent from an MCP server](https://learn.microsoft.com/en-us/plugins/build-mcp-plugins)
