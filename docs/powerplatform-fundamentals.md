# Power Platform 全景、许可、环境与 ALM（Week 13 笔记）

> 背景：2026-12-15 无 M365/Entra 租户。标准试用需要工作/学校账号；Power Apps Developer Plan 自 2026-11-15 起
> 不再创建新环境；Dataverse for Teams 也禁止新建。因此本周按「理论 + 设计 + 本地 PAD + PL-900」执行，
> 所有依赖云上 Dataverse / 试用环境的操作统一标记「待租户」，不伪造环境或截图。
> 价格与政策以微软官方页面为准。

## 1. Power Platform 全景

### 1.1 五大件 + 数据与治理

| 组件 | 一句话定位 | 本项目对应 |
| --- | --- | --- |
| **Power Apps** | 低代码应用：Canvas（自由布局）、Model-driven（基于 Dataverse 表自动生成列表/表单/视图）、Code apps（代码优先） | 未来做「维修工单」前台与审批端 |
| **Power Automate** | 流程自动化：Cloud flow（云端定时/事件 + 连接器）、Desktop flow（PAD，本地桌面/文件/Excel 自动化） | 已用 PAD 跑通「读 CSV → 日报」 |
| **Power BI** | 报表与分析：Desktop 建模、Service 发布共享 | 阶段三后段做费用/工单看板 |
| **Power Pages** | 对外低代码门户站点 | 可选：给外部报修人用 |
| **Copilot Studio** | 低代码构建、部署、管理智能体（agent） | 可选：设备维修问答/助手 |
| **Dataverse** | 数据平台：表、列、关系、选项集、业务规则、安全角色、审计、ALM 一体 | Week 15+ 建模对象（当前只做设计） |
| **连接器（Connectors）** | 让应用/流访问数据源与服务：标准 / 高级 / 自定义 | 见第 2 节 |
| **AI Builder / Plan Designer / 环境与解决方案** | 低代码 AI 能力、从需求生成方案蓝图、治理与 ALM | 了解即可 |

**关键区分（能脱稿讲）：**

- **Canvas App vs Model-driven App**：Canvas 是「自己摆界面」，可连多种数据源；Model-driven 是「先建 Dataverse 表，界面自动生成」，适合业务系统。
- **Cloud flow vs Desktop flow**：Cloud flow 在云端由事件/定时触发，用连接器，需要环境与许可；Desktop flow 在 Windows 本机跑 UI/文件/Excel 自动化，个人账号可本地用。
- **Dataverse ≠ 普通 SQL**：它把表/关系/选项集/业务规则/安全角色/审计/ALM 打包成一个平台，直接用模型驱动应用和流。
- **Solution**：把表、应用、流、环境变量、连接引用打包，用于开发→测试→生产迁移。

**何时用低代码**：流程标准化、表单 + 审批 + 报表、快速迭代、业务人员参与。
**何时不用**：复杂事务、高并发、深度定制的后端（这类仍交给 .NET API，例如本项目的 Maintenance.Api）。

## 2. 许可分级与连接器

### 2.1 连接器分级

| 类别 | 含义 | 例子 |
| --- | --- | --- |
| **标准连接器** | 多数随 Microsoft 365 许可可用（不含独立 Power Platform 许可） | SharePoint、Outlook、OneDrive for Business、Excel Online、Microsoft Teams |
| **高级连接器** | 需要 Power Apps / Power Automate Premium 或按应用许可 | SQL Server、Salesforce、Oracle、HTTP、**Dataverse**、自定义连接器 |
| **自定义连接器** | 把自有 REST API 包成连接器（需 OpenAPI 描述） | 把 `Maintenance.Api` 包成自定义连接器 |

> 注意：Dataverse 连接器在云上通常属高级能力；本地 PAD 的桌面流不需要云连接器。

### 2.2 许可分层（不背价格，讲清定位）

| 许可 / 能力 | 要点 | 我们的情况 |
| --- | --- | --- |
| **Power Apps Premium / per app** | 使用 Dataverse、高级/自定义连接器、Model-driven 等 | 不买 |
| **Power Automate Premium / per user** | 高级连接器、云端流、托管身份等 | 不买 |
| **标准连接器** | 随部分 Microsoft 365 许可可用 | 无租户，云连接器用不了 |
| **Power Automate Desktop（PAD）** | 个人 Microsoft 账号可本地使用桌面流；云流/高级连接器另算 | ✅ 已在本机跑通 |
| **Power BI Desktop** | 个人免费；发布/共享需 Pro 或 PPU | 阶段三后段用 |
| **Developer Plan** | 2026-11-15 起不再创建新环境；旧环境有停用/删除时间线 | ❌ 不再依赖 |
| **Dataverse for Teams** | 2026-11-15 起禁止新建 | ❌ 不再依赖 |
| **标准试用** | 需工作/学校账号；30 天 + 可申请一次 +30 天；限制多（不能备份/复制/重置） | 无租户，无法开 |

**成本立场**：个人学习预算 ≤ US$29.9/月，不买 Premium、不注册试用、不找代购/共享账号。
企业长期方案写「公司 managed 环境 + 按需购买 Premium」，不写个人硬扛。

### 2.3 为什么我们做不了云上 Dataverse（边界说明）

- 标准试用与环境创建需要**工作/学校账号**，个人 Microsoft 账号不支持；
- Developer Plan 自 2026-11-15 起**不再创建新环境**，Dataverse for Teams 也禁止新建；
- 不伪造租户、不买共享账号。因此 Week 13–18 的 Dataverse/Power Apps 以**设计 + 本地可跑部分（PAD / Power BI Desktop）**推进，
  真实云端构建统一「待租户」。

## 3. 环境与安全

### 3.1 环境（Environment）

- 环境是 Power Platform 的**隔离边界**：开发 / 测试 / 生产各一个，表、应用、流不跨环境；
- **默认环境（Default）**通常与租户绑定，生产不要直接使用默认环境；
- **标准试用环境**：需工作/学校账号；30 天，可申请一次 +30 天延期；到期冻结/删除；试用环境不能备份/复制/重置；
- **Developer Plan**：2026-11-15 起不再创建新环境；旧环境有挂起/删除时间线（以官方公告为准）；
- **Dataverse for Teams**：同样不再新建；
- 个人账号无法创建标准试用环境，**不要反复尝试**。

### 3.2 安全角色与业务部门

- **Business Unit（业务部门）**：数据归属边界，用户属于某个 BU；
- **Security Role（安全角色）**：表级权限（Create / Read / Write / Delete / Append / Append To / Assign / Share）
  + 记录级范围（User / Business Unit / Parent:Child Business Unit / Organization）；
- 同一角色、不同 BU 或记录归属，可见数据不同；
- **最小权限**：Employee / Engineer / Admin 分开，普通用户不给 Delete 与系统管理员；
- **审计**：对表和列开启 Auditing，用 Audit History 追踪变更（详见数据模型文档的审计章节）。

### 3.3 解决方案与 ALM

| 概念 | 要点 |
| --- | --- |
| **Unmanaged solution** | 开发环境使用，可直接修改 |
| **Managed solution** | 测试/生产使用，锁定；通过升级/补丁推进 |
| **Environment Variable** | 环境相关配置（URL、开关）不写死，随环境取值 |
| **Connection Reference** | 连接器凭据引用，迁移时不带密码，目标环境再绑定 |
| **Solution Layer** | 托管层 + 非托管层叠加，便于排查「谁改的」 |
| **导出备份** | 到期前导出 solution（非托管/托管）+ 数据（CSV/Excel） |

**环境与解决方案的关系**：环境是「运行容器」，解决方案是「可搬运的交付物」。先在开发环境用非托管 solution 做，
导出为托管 solution 导入测试/生产环境；环境变量与连接引用保证同一份 solution 在不同环境绑定不同值。

## 4. 到期应对与成本方案

### 4.1 如果将来有公司/学校租户

1. 用工作/学校账号创建标准试用环境（30 天，可申请一次 +30 天）；
2. 到期前**导出**：非托管/托管 solution + 关键数据（CSV/Excel）；
3. 长期迁移到公司 managed 环境；按需购买 Premium（Power Apps / Power Automate）；
4. 全程记录环境变量与连接引用，保证可重建。

### 4.2 如果一直无租户

- 云上 Dataverse / Power Apps / 云流只做**设计与文档**，不依赖试用；
- 本地继续：Power Automate Desktop（桌面流）+ Power BI Desktop + PL-900；
- 把「Tenant Day 清单」作为租户就绪后的执行脚本。

### 4.3 不做清单

- 不用个人账号注册试用；不买共享/代购账号；不为「看起来有环境」伪造截图或输出。

## 5. 参考

- [PL-900 官方学习路径：Describe the business value of Microsoft Power Platform](https://learn.microsoft.com/en-us/training/paths/describe-business-value-microsoft-power-platform/)
- [PL-900 官方学习路径：Explore the Fundamentals of Microsoft Power Platform](https://learn.microsoft.com/en-us/training/paths/pl-900-power-platform-fundamentals/)
- [PL-900 考试学习指南](https://learn.microsoft.com/en-us/credentials/certifications/resources/study-guides/pl-900)
- [Power Platform 开发者入门](https://learn.microsoft.com/en-us/power-platform/developer/get-started)
- 关联：[powerplatform-data-model.md](powerplatform-data-model.md)、[pl-900-notes.md](pl-900-notes.md)
