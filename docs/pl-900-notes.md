# PL-900 学习笔记（模块 1–2 + 模块 3 概览 + 自测）

> 目标：能 2 分钟讲清「Power Platform 是什么、许可怎么分」，并用本项目的维修工单场景举例。
> 版本提示：PL-900 英文版 2026-12-18 换版，考前以官方 study guide 为准。
> 2026 考纲领域（study guide）：业务价值 5–10%、环境管理 20–25%、Power Apps 20–25%、Power Automate 20–25%、
> Copilot Studio 智能体 20–25%。

## 1. 模块 1：Describe the business value of Microsoft Power Platform services

**一句话**：Power Platform 是一套低代码、AI 增强的产品组合，用来构建应用、自动化流程、分析数据、搭建站点、
创建智能体，帮组织解决数据孤岛、手工流程、报表滞后的问题。

### 1.1 解决的业务问题

- 数据分散在多个系统，靠手工复制/邮件传递；
- 流程走纸张/Excel，审批慢、无留痕；
- 业务想快速试错，但排期等不到开发资源；
- 低代码让业务人员参与，IT 仍可治理（环境、安全角色、ALM）。

### 1.2 产品组成（必背）

| 产品 | 作用 | 维修工单场景 |
| --- | --- | --- |
| **Power Apps** | 构建应用：Canvas（自由布局）、Model-driven（基于 Dataverse 表自动生成）、Code apps（代码优先） | 报修单表单、审批端 |
| **Power Automate** | 自动化流程：Cloud flow（云端事件/定时 + 连接器）+ Desktop flow（PAD，本地 UI/文件/Excel） | 关闭工单后通知；本地日报 |
| **Power BI** | 数据分析与可视化：Desktop 建模、Service 发布共享 | 工单量/超时/费用看板 |
| **Power Pages** | 对外低代码门户站点 | 外部报修入口 |
| **Copilot Studio** | 低代码构建、部署、管理智能体（agent） | 设备维修问答助手 |

### 1.3 数据与集成底座

- **Dataverse**：平台的公共数据基础（表、关系、选项集、业务规则、安全、审计、ALM）。
- **连接器（Connectors）**：连接各类数据源和服务（标准 / 高级 / 自定义）。
- **Copilot 与生成式 AI**：在应用/流/报表里内嵌 AI 辅助（如用自然语言生成应用草稿、写提示词）。
- **AI Builder**：低代码 AI 能力（表单处理、预测等）。
- **Plan Designer**（Power Apps 中）：从业务需求描述生成数据模型、应用与流程的方案蓝图。

## 2. 模块 2：Describe the business value of extending business solutions by using Microsoft Power Platform

**一句话**：Power Platform 不是孤岛——它原生融入 Microsoft 365，也能连本地系统，并可通过 Copilot Studio 与 Plan Designer 扩展为智能体与端到端方案。

### 2.1 与 Microsoft 365 的原生集成

- 数据与服务：SharePoint、Outlook、Excel、OneDrive、Teams；
- 身份：Microsoft Entra ID（登录、权限、条件访问）；
- 体验：应用/卡片/审批嵌入 Teams、Outlook；Power BI 嵌入 Teams；
- 例：工单关闭 → Power Automate 发 Outlook 邮件 + Teams 通知；工单归档到 SharePoint 列表。

### 2.2 连接本地（on-premises）系统

- **本地数据网关（On-premises data gateway）**：让云端流/应用安全访问内网数据库、文件共享；
- 本地连接器：SQL Server、SharePoint Server、文件系统等；
- 边界：网关需在组织内网部署并由管理员管理，个人学习环境通常没有。

### 2.3 Copilot Studio（智能体）

- 低代码构建对话式 agent：**主题（Topics）**、**动作（Actions）**、**知识源**、**连接器**；
- 可发布到 Teams、网站等渠道；可编排多步骤流程；
- 例：员工在 Teams 问「工单 #12 什么状态」→ agent 调连接器/动作查询并回复。

### 2.4 Plan Designer

- 在 Power Apps 中从需求描述出发，生成**数据模型 + 应用 + 流程**的端到端方案草稿；
- 强调「先规划、再生成」，帮助团队快速对齐范围；
- 注意：生成的是草稿，仍需按安全/权限/业务规则评审。

## 3. 模块 3（概览）：Describe Microsoft Dataverse

> 有余力时深入；本仓库的建模练习见 [powerplatform-data-model.md](powerplatform-data-model.md)。

- Dataverse 是 Power Platform 的智能数据底座，也是 Copilot/agent 的数据基础；
- **表**：标准表（如 Account/Contact）+ 自定义表；**列**类型（文本、数字、日期、选项集、查找、计算列、汇总列等）；
- **关系**：1:N、N:N；查找列与级联行为；
- **选项集（Choice）**：英文内部值 + 中文显示标签；
- **业务规则**：条件 → 动作，无需写代码实现校验/必填/锁定；
- **安全**：业务部门（BU）+ 安全角色 + 记录级范围（User/BU/Parent:Child/Organization）+ 审计；
- **治理**：环境、解决方案（托管/非托管）、环境变量、连接引用；
- **AI-ready**：表与治理直接支撑 Copilot/agent 的安全访问。

## 4. 自测（20 题，≥14 题 = 70%）

> 先自己作答，再对照第 5 节答案；错题抄到「错题本」。

1. 下列哪项**不是** Power Platform 的五大产品之一？A. Power Apps B. Power Automate C. Power BI D. **Power Shell**
2. 自由布局、可连多种数据源的应用类型是？A. **Canvas App** B. Model-driven App C. Power Pages D. Copilot Studio
3. 基于 Dataverse 表自动生成列表/表单/视图的应用类型是？A. Canvas App B. **Model-driven App** C. Desktop flow D. Power BI
4. 在 Windows 本机做 UI/文件/Excel 自动化的流类型是？A. Cloud flow B. **Desktop flow（PAD）** C. Business rule D. Connector
5. Power Platform 的公共数据基础是？A. SharePoint B. **Dataverse** C. Excel D. SQL Server
6. 让应用/流访问外部服务的组件叫？A. Solution B. **Connector** C. Environment D. Business Unit
7. 把表、应用、流、环境变量、连接引用打包用于环境迁移的是？A. **Solution** B. View C. Column D. Audit
8. 环境（Environment）的主要作用是？A. 提升性能 B. **隔离边界（开发/测试/生产）** C. 自动写代码 D. 替代 Entra ID
9. 标准试用环境通常是多少天？A. 7 B. 14 C. **30** D. 90
10. 标准试用环境是否支持备份/复制/重置？A. 支持 B. **不支持（限制多）** C. 只有复制 D. 只有备份
11. 业务部门（Business Unit）的作用是？A. 计费单位 B. **数据归属/可见性边界** C. 网络区域 D. 许可类型
12. 安全角色中，能看到整个组织数据的记录范围是？A. User B. Business Unit C. **Organization** D. Parent:Child
13. 下列属于高级连接器的是？A. SharePoint B. Outlook C. **SQL Server** D. OneDrive
14. 把自有 REST API 接入 Power Platform 应使用？A. 标准连接器 B. **自定义连接器** C. 本地数据网关 D. Solution Layer
15. 在 Teams/Outlook 里实现「工单关闭后通知」最常用的组件是？A. Power BI B. **Power Automate Cloud flow** C. Power Pages D. Dataverse
16. 低代码构建、发布智能体的产品是？A. Power BI B. Power Pages C. **Copilot Studio** D. Power Apps
17. 从业务需求描述生成数据模型/应用/流程草稿的是？A. AI Builder B. **Plan Designer** C. Data gateway D. Business Rule
18. 让云端流访问内网数据库需要？A. 自定义连接器 B. **本地数据网关（On-premises data gateway）** C. Solution Layer D. Environment Variable
19. 开发环境使用的解决方案类型是？A. **Unmanaged** B. Managed C. Read-only D. Locked
20. 环境相关配置（URL/开关）迁移时不写死、按环境取值的是？A. Connection Reference B. **Environment Variable** C. Solution Layer D. Business Unit

## 5. 答案与错题本

答案：1-D、2-A、3-B、4-B、5-B、6-B、7-A、8-B、9-C、10-B、11-B、12-C、13-C、14-B、15-B、16-C、17-B、18-B、19-A、20-B。

| 题号 | 我的答案 | 是否正确 | 错因 / 复习点 |
| --- | --- | --- | --- |
| | | | |

**得分**：___ / 20（≥14 通过本模块自测）。

## 6. 官方入口

- 学习路径 1：[Describe the business value of Microsoft Power Platform](https://learn.microsoft.com/en-us/training/paths/describe-business-value-microsoft-power-platform/)
- 学习路径 2：[Explore the Fundamentals of Microsoft Power Platform](https://learn.microsoft.com/en-us/training/paths/pl-900-power-platform-fundamentals/)
- 认证页：[Power Platform Fundamentals](https://learn.microsoft.com/en-us/credentials/certifications/power-platform-fundamentals/)
- 考试学习指南：[Study guide for Exam PL-900](https://learn.microsoft.com/en-us/credentials/certifications/resources/study-guides/pl-900)
