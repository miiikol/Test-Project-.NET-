# SharePoint 归档（无租户代码轨）

> 目标：工单关闭后把归档 HTML 与元数据写入 SharePoint 文档库和列表。
> 无租户时完成代码、mock 测试与权限方案；真实建库、上传、检索、权限授予必须租户，不伪造结果。

## 1. 模型与代码结构

| 概念 | 说明 | 代码 |
| --- | --- | --- |
| Site | SharePoint 站点，配置 SiteId 或 Hostname + Path | `SharePointSite` |
| Drive | 文档库，按名称解析，默认 `Documents` | `SharePointDrive` |
| List | 归档元数据列表，默认 `TicketArchives` | `SharePointList` |
| 归档服务 | 解析 → 幂等检查 → 上传 HTML/PDF/附件 → 写行 | `ISharePointArchiveService` |
| 文档渲染 | HTML 与最小合法 PDF 记录 | `IArchiveDocumentRenderer` / `SimpleArchiveDocumentRenderer` |
| 附件集合 | 关闭工单时可附带的文件，无租户时为空集合 | `ITicketAttachmentProvider` |

```
src/Maintenance.Api/SharePoint/
  SharePointOptions.cs               站点 / 库 / 列表 / 分片配置
  SharePointModels.cs                site / drive / list / 元数据 / 结果
  ISharePointArchiveService.cs       归档接口
  NoOpSharePointArchiveService.cs    SharePoint:Enabled=false 时空实现
  IArchiveDocumentRenderer.cs        HTML / PDF 渲染抽象
  SimpleArchiveDocumentRenderer.cs   HTML + 最小合法 PDF 1.4
  TicketAttachment.cs                附件模型与提供者抽象
  GraphSharePointArchiveService.cs   解析、幂等、HTML/PDF/附件上传、写行
  SharePointFileUploader.cs          小文件 PUT 与分片上传
```

工单关闭钩子在 `TicketEndpoints.CloseTicket`：关闭成功后调用归档，异常只记 Warning，HTTP 仍返回 200。

## 2. 归档流程

1. 解析站点：`GET /sites/{site-id}`，或 `GET /sites/{hostname}:/{path}`。
2. 解析文档库：`GET /sites/{site-id}/drives`，按 `DriveName` 匹配。
3. 解析列表：`GET /sites/{site-id}/lists`，按 `ListName` 匹配。
4. 幂等检查：`GET /sites/{site-id}/lists/{list-id}/items?$expand=fields&$filter=fields/TicketId eq '42'`，已存在则直接返回 `null`，不重复上传。
5. 生成归档文档：HTML 记录（标题、设备、状态、创建时间、关闭人、关闭时间、归档文件数）与最小合法 PDF 记录。
6. 上传到文档库：`/drives/{drive-id}/root:/{folder}/{file}:/content`，依次上传 `ticket-{id}.html`、`ticket-{id}.pdf` 与附件 `attachments/{fileName}`。
7. 写入列表行：`POST /sites/{site-id}/lists/{list-id}/items`，`FileCount = 2 + 附件数`。
8. 返回归档 URL（HTML 文件 `webUrl`）与元数据。

## 3. 归档元数据

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `TicketId` | 文本 | 工单编号，幂等键；真实租户中建议设为索引列 |
| `Device` | 文本 | 设备名称 |
| `ClosedBy` | 文本 | 关闭人用户名（来自 JWT） |
| `ClosedAt` | 文本（ISO 8601） | 关闭时间 |
| `Status` | 文本 | 固定 `Closed` |
| `FileCount` | 数字 | 归档文件数量，动态计算：HTML + PDF + 附件数 |
| `ArchiveUrl` | 文本 | 归档文件 `webUrl` |

## 4. 文件上传策略

| 场景 | 方式 |
| --- | --- |
| 小于 `SmallFileThresholdBytes`（默认 4 MiB） | 单次 `PUT .../content` |
| 大于等于阈值 | `POST .../createUploadSession` + 分片 `PUT` |

分片要求：

- 每片大小必须是 **320 KiB 的整数倍**（Graph 硬性限制），默认 `ChunkSizeBytes = 3,242,752`（320 KiB × 10）。
- 每片带 `Content-Range: bytes {start}-{end}/{total}`。
- 中间片返回 202，最后一片返回 201 并携带最终文件信息。
- 配置不是 320 KiB 倍数时，上传器直接抛 `ArgumentOutOfRangeException`，启动校验也会拒绝。

## 5. 配置

```json
"SharePoint": {
  "Enabled": false,
  "SiteId": "",
  "SiteHostname": "",
  "SitePath": "",
  "DriveName": "Documents",
  "ListName": "TicketArchives",
  "ArchiveFolder": "TicketArchives",
  "SmallFileThresholdBytes": 4194304,
  "ChunkSizeBytes": 3276800
}
```

```powershell
$env:SharePoint__Enabled = "true"
$env:SharePoint__SiteId = "contoso.sharepoint.com,<siteCollectionId>,<webId>"
$env:SharePoint__DriveName = "Documents"
$env:SharePoint__ListName = "TicketArchives"
```

> `SharePoint:Enabled=true` 必须同时启用 `Graph:Enabled=true`，两者共用 Entra 应用凭据；否则启动直接报错。

## 6. 权限设计（Sites.Selected 最小权限）

不要直接使用 `Sites.ReadWrite.All`。推荐 **Sites.Selected**：

1. Entra 应用添加 `Sites.Selected`（Application），管理员同意。
2. 由管理员或授权脚本把应用授予到**指定站点**：

```http
POST https://graph.microsoft.com/v1.0/sites/{site-id}/permissions
{
  "roles": ["write"],
  "grantedToIdentities": [
    {
      "application": {
        "id": "<client-id>",
        "displayName": "Maintenance-M365"
      }
    }
  ]
}
```

3. 应用只能访问被授予的站点，不能遍历其他站点。

三级权限对应关系：

| 层级 | Graph 资源 | 需要的权限 |
| --- | --- | --- |
| 站点 | `/sites/{id}` | `Sites.Selected` + 站点 write 授权 |
| 库（Drive） | `/sites/{id}/drives` | 继承站点授权 |
| 项（List Item / File） | `/lists/{id}/items`、`/drives/{id}/root/...` | 继承库授权 |

检索方式：

- 列表检索：`GET /sites/{id}/lists/{listId}/items?$expand=fields&$filter=fields/TicketId eq '42'`（`TicketId` 需索引）。
- 全文检索：`POST /search/query`，`entityTypes: ["listItem"]`，需要 `Sites.Read.All` 或对应站点授权。

PnP 简介：

- **PnPjs**：前端/Node 场景封装 Graph 与 SharePoint REST，适合做批量列表操作。
- **PnP PowerShell**：`Connect-PnPOnline` + `Add-PnPSiteCollectionAppPermission` 等命令，适合租户初始化与权限脚本。
- 本项目不引入 PnP 依赖，保持 Graph REST 最小实现；租户初始化可用 PnP PowerShell 完成。

## 7. 测试覆盖（无租户）

| 测试文件 | 场景 |
| --- | --- |
| `SharePointFileUploaderTests` | 小文件单次 PUT；大文件 createUploadSession + Content-Range 分片；非法分片大小抛错；按 ContentType 上传 |
| `ArchiveDocumentRendererTests` | HTML 元数据与归档文件数；PDF 头 / 尾与内容 |
| `GraphSharePointArchiveServiceTests` | site/drive/list 解析、HTML + PDF 上传、附件上传与动态 `FileCount`、列表行字段、已有记录幂等跳过 |
| `TicketArchiveTests` | 关闭成功后归档一次、关闭人来自 JWT、归档失败不影响关闭、重复关闭不重复归档 |
| `GraphBatchReaderTests` | `$batch` 请求结构与响应解析 |
| `GraphSubscriptionServiceTests` | 订阅创建 / 续订 / 上限 / 必填校验 |
| `GraphNotificationDeduplicatorTests` | TTL 内去重、不同 key、过期后重新接受 |

## 8. 租户就绪后的验收步骤

1. 在目标站点创建文档库 `Documents` 与列表 `TicketArchives`，按第 3 节创建列，并把 `TicketId` 设为索引列。
2. Entra 应用添加 `Sites.Selected`（Application）并授予管理员同意，然后按第 6 节把站点 write 权限授予应用。
3. 配置 `Graph:Enabled=true` 与 `SharePoint:Enabled=true`，填入 `SiteId`、`DriveName`、`ListName`。
4. 启动 API，用 admin 关闭一个工单。
5. 检查文档库出现 `TicketArchives/ticket-{id}.html` 与 `ticket-{id}.pdf`，列表新增一行且 `FileCount` 与实际文件数一致。
6. 再次调用关闭接口应返回 409，且列表不新增行。
7. 截图 / 录屏留档，更新 [m365-setup.md](m365-setup.md) 追踪表。

> 无租户时不要把 mock 测试结果当作真实归档证据；真实建库、上传、检索与权限统一标记「待租户」。
> PDF 为代码生成的最小合法 1.4 文档（仅 ASCII 文本、不可搜索）；附件通过 `ITicketAttachmentProvider` 抽象提供，当前注册的是返回空集合的 NoOp 实现，接入真实附件来源待租户。

## 9. 常见问题

- **列表过滤报错**：`$filter` 依赖 `TicketId` 索引列，否则 Graph 返回 `invalidRequest`。
- **分片失败**：确认每片是 320 KiB 倍数且 `Content-Range` 连续；最后一片可以不是倍数。
- **403**：检查 `Sites.Selected` 是否已授予到具体站点，以及应用是否管理员同意。
- **文件名冲突**：上传会话使用 `@microsoft.graph.conflictBehavior=replace`，重复执行会覆盖同名 HTML / PDF / 附件。
- **多实例部署**：订阅、去重状态都在进程内，多实例需改为持久化或分布式缓存；`TicketId` 在租户侧务必建索引列，否则幂等过滤会失败。
- **PDF 中文变 `?`**：默认 `SimpleArchiveDocumentRenderer` 只嵌入 Helvetica（ASCII），真实中文 PDF 需要 Unicode 字体或 PDF 库；启动时会打 Warning 提示。
- **归档没有附件**：`ITicketAttachmentProvider` 默认 `NoOpTicketAttachmentProvider` 返回空集合，接入真实附件存储后替换注册即可。
