# Azure 部署指南

本地用 `docker compose` 完成全部验收，云端按本文步骤执行即可。真实订阅可用后，把文末「云端 URL」占位替换为实际地址。

## 1. 前提

- 已安装 Azure CLI 2.94+，执行 `az version` 可查看
- 已有一个可用的 Azure 订阅（学生账号、免费试用或企业订阅均可）
- 本地镜像已通过 `docker compose build` 验证，`docker compose up` 可跑通验收

> 没有订阅也可以推进：本地 compose 验收 + 本文档 + `az bicep build` / `az deployment group what-if` 的干跑校验，等订阅就绪后直接执行第 3 节。

## 2. 部署目标

推荐 **Azure Container Apps（消费计划）**：

- 无需管理虚拟机，按用量计费，闲置可缩到 0
- 原生支持容器、外部 HTTPS 入口、环境变量与密钥
- 镜像由 ACR 云端构建（`az acr build`），本地不需要 Docker

数据层说明：当前项目使用 SQLite，容器重建后数据会丢失。演示阶段可以接受；需要持久化时挂载 Azure Files，或按第 6 节切换 Azure SQL。

## 3. 一键部署（Container Apps + ACR）

以下命令在 Bash / Azure Cloud Shell 中执行，变量按需修改。

```bash
az login
az account set --subscription "<订阅ID或名称>"

RG=rg-maintenance-demo
LOCATION=eastasia
ACR=maintenanceacr$RANDOM
APP=maintenance-api
ENVNAME=maintenance-env

# 3.1 资源组与镜像仓库
az group create -n $RG -l $LOCATION
az acr create -n $ACR -g $RG --sku Basic

# 3.2 在云端构建镜像（使用仓库根目录的 Dockerfile）
az acr build -r $ACR -t maintenance-api:v1 -f Dockerfile .

# 3.3 安装扩展并注册资源提供程序
az extension add --name containerapp --upgrade
az provider register --namespace Microsoft.App
az provider register --namespace Microsoft.OperationalInsights

# 3.4 创建 Container Apps 环境
az containerapp env create -n $ENVNAME -g $RG -l $LOCATION

# 3.5 创建容器应用（外部入口，容器端口 8080）
#     必须使用 Production：Development 会注册无鉴权的 /api/dev/*，
#     暴露到公网等于把清库和灌数据接口交给所有人。
az containerapp create -n $APP -g $RG \
  --environment $ENVNAME \
  --image $ACR.azurecr.io/maintenance-api:v1 \
  --target-port 8080 \
  --ingress external \
  --min-replicas 0 --max-replicas 1 \
  --env-vars \
    ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:8080 \
    "ConnectionStrings__Default=Data Source=/app/data/maintenance.db" \
    Jwt__Issuer=Maintenance.Api \
    Jwt__Audience=Maintenance.Api.Client \
    Jwt__ExpiryMinutes=60

# 3.6 用系统托管身份拉取 ACR 镜像（无需 admin 密码）
az containerapp identity assign -n $APP -g $RG --system-assigned
PRINCIPAL_ID=$(az containerapp identity show -n $APP -g $RG --query principalId -o tsv)
ACR_ID=$(az acr show -n $ACR -g $RG --query id -o tsv)
az role assignment create --assignee $PRINCIPAL_ID --scope $ACR_ID --role AcrPull
az containerapp registry set -n $APP -g $RG --server $ACR.azurecr.io --identity system

# 3.7 写入密钥：JWT 签名密钥 + 首个管理员密码
JWT_KEY=$(openssl rand -base64 48)
ADMIN_PASSWORD=$(openssl rand -base64 24)
az containerapp secret set -n $APP -g $RG \
  --secrets "jwt-signing-key=$JWT_KEY" "bootstrap-admin-password=$ADMIN_PASSWORD"

# Bootstrap__AdminPassword 从密钥读取；用户名不是敏感信息，直接作为普通变量
az containerapp update -n $APP -g $RG \
  --set-env-vars Jwt__SigningKey=secretref:jwt-signing-key \
    Bootstrap__AdminUsername=admin \
    Bootstrap__AdminPassword=secretref:bootstrap-admin-password

echo "初始管理员：admin / $ADMIN_PASSWORD （只显示这一次，请立即保存）"

# 3.8 获取公网地址
az containerapp show -n $APP -g $RG --query properties.configuration.ingress.fqdn -o tsv
```

最后一条命令输出形如 `maintenance-api.xxxx.eastasia.azurecontainerapps.io`。

### 生产环境与首个管理员

`Production` 环境下的行为：

- 不注册 `/api/dev/seed`、`DELETE /api/dev/tickets`，也不暴露 Scalar 接口文档
- 启用 HSTS
- 启动时执行迁移和工单示例数据；**不**写入 employee / engineer / admin 测试账号
- 若 `Users` 表为空，则按 `Bootstrap__AdminUsername` / `Bootstrap__AdminPassword` 创建首个管理员
  （密码至少 12 个字符；未配置时启动日志会给出警告，此时无人能登录）

登录并确认可用后，立即移除 Bootstrap 配置，避免密码长期留在环境变量里：

```bash
az containerapp secret remove -n $APP -g $RG --secret-names bootstrap-admin-password
az containerapp update -n $APP -g $RG --remove-env-vars Bootstrap__AdminUsername Bootstrap__AdminPassword
```

之后用管理员账号通过正常业务流程创建其他账号（或临时改回带 Bootstrap 配置的步骤补建）。

### 健康探针

镜像自带 `HEALTHCHECK`（打 `/health`），但 Container Apps 不读取镜像的 HEALTHCHECK，
需要在应用侧配置 HTTP 探针。默认的 TCP 探针只能判断端口通，建议改成：

```yaml
# probes.yaml —— image 必须与当前 revision 使用的镜像一致
properties:
  template:
    containers:
      - name: maintenance-api
        image: <ACR名>.azurecr.io/maintenance-api:v1
        probes:
          - type: Startup
            httpGet: { path: /health, port: 8080 }
            initialDelaySeconds: 5
            periodSeconds: 5
            failureThreshold: 30
          - type: Liveness
            httpGet: { path: /health, port: 8080 }
            periodSeconds: 15
            timeoutSeconds: 3
            failureThreshold: 3
          - type: Readiness
            httpGet: { path: /health/ready, port: 8080 }
            periodSeconds: 10
            timeoutSeconds: 3
            failureThreshold: 6
```

```bash
az containerapp update -n $APP -g $RG --yaml probes.yaml
```

- `/health`：进程存活，不依赖数据库；数据库临时不可用时不会触发重启
- `/health/ready`：数据库可连接才返回 200，否则 503，流量不会进入未就绪副本

## 4. 数据持久化（可选）

SQLite 文件在容器重建后丢失。需要保留数据时挂载 Azure Files：

```bash
STORAGE=maintenancestore$RANDOM
SHARE=maintenance-data

az storage account create -n $STORAGE -g $RG -l $LOCATION --sku Standard_LRS
KEY=$(az storage account keys list -n $STORAGE -g $RG --query "[0].value" -o tsv)
az storage share create --account-name $STORAGE --account-key "$KEY" --name $SHARE

az containerapp env storage set -n $ENVNAME -g $RG \
  --name maintenance-files \
  --storage-type AzureFile \
  --azure-file-account-name $STORAGE \
  --azure-file-account-key "$KEY" \
  --azure-file-share-name $SHARE \
  --access-mode ReadWrite

az containerapp update -n $APP -g $RG \
  --set-env-vars "ConnectionStrings__Default=Data Source=/app/data/maintenance.db" \
  --add-volume name=data,type=azureFile,storage-name=maintenance-files \
  --add-volume-mount volumeName=data,mountPath=/app/data
```

## 5. 验收清单

| 项目 | 本地（compose） | 云端（Container Apps） |
| --- | --- | --- |
| 存活检查 | `curl -f http://localhost:65532/health` 返回 200 `Healthy` | 探针 Liveness 指向 `/health`，Revision 正常 |
| 就绪检查 | `curl -f http://localhost:65532/health/ready` 返回 200 | 探针 Readiness 指向 `/health/ready` |
| 容器状态 | `docker compose ps` 的 STATUS 显示 `healthy` | Revision 状态 `Running`，副本数 >= 1 |
| 登录 | `POST /api/auth/login` 返回 200 + accessToken | 使用 Bootstrap 管理员账号登录，连续 5 次错误后返回 429 |
| 未认证 | 访问 `/api/tickets` 返回 401 + `WWW-Authenticate: Bearer` | 同左 |
| 权限矩阵 | employee 创建 201 / 更新 403；engineer 更新 200；admin 关闭 200 | 同左 |
| 安全头 | `X-Content-Type-Options`、`X-Frame-Options`、CSP、无 `Server` 头 | 同左 |
| Development 接口 | 本地开发时 `/api/dev/*`、`/scalar/v1` 可用 | **Production 下访问应返回 404** |
| 数据库 | 命名卷 `maintenance-data` 持久化 | Azure Files 或 Azure SQL |

本地验证命令示例（先 `cp .env.example .env` 并填写 `JWT_SIGNING_KEY`，再 `docker compose up -d --build`）：

```bash
# 等待健康检查通过
docker compose ps

curl -i http://localhost:65532/health
curl -i http://localhost:65532/health/ready

curl -i -X POST http://localhost:65532/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"employee","password":"Employee#123"}'
```

云端确认 `Production` 生效（`/api/dev/seed` 与 Scalar 必须是 404）：

```bash
curl -i -X POST https://<fqdn>/api/dev/seed?count=1
curl -i https://<fqdn>/scalar/v1
```

## 6. 切换 Azure SQL（后续）

项目已用 EF Core，切库只需三步：

1. 安装 `Microsoft.EntityFrameworkCore.SqlServer`，把 `UseSqlite` 换成 `UseSqlServer`
2. 重新生成迁移并应用到 Azure SQL
3. 把 `ConnectionStrings__Default` 换成 Azure SQL 连接串，密码放入 Container Apps secret

```bash
az sql server create -n maintenance-sql -g $RG -l $LOCATION --admin-user sqladmin --admin-password "<强密码>"
az sql db create -n MaintenanceDb -g $RG -s maintenance-sql --service-objective Basic
az containerapp secret set -n $APP -g $RG --secrets "sql-connection=<连接串>"
az containerapp update -n $APP -g $RG --set-env-vars ConnectionStrings__Default=secretref:sql-connection
```

## 7. 成本与清理

- Container Apps 消费计划：缩到 0 时不收取计算费用，仅保留环境与存储的少量费用
- ACR Basic：约每天几毛钱
- 演示结束后清理全部资源：

```bash
az group delete -n $RG --yes --no-wait
```

## 8. 没有订阅时的替代方案

- **Microsoft Learn 沙箱**：免费、无需信用卡，每次约 2 小时，可完整执行第 3 节命令（资源在沙箱结束时会自动删除）
- **Azure for Students**：学生邮箱注册，免信用卡，含 $100 额度
- **Cloudflare Tunnel**：本地 compose 起服务后用 `cloudflared tunnel --url http://localhost:65532` 获得临时公网 HTTPS 地址，适合录屏演示。注意本地 compose 默认是 `Development`，公网暴露前必须把 `ASPNETCORE_ENVIRONMENT` 改为 `Production` 并配置 Bootstrap 管理员，否则 `/api/dev/*` 会一起暴露。

## 9. 云端 URL

部署完成后把实际地址填写到这里：

- 接口地址：`https://<fqdn>`（待补）
- 健康检查：`https://<fqdn>/health`（待补）
- 接口文档：Production 下不暴露 Scalar；需要时在本地 `ASPNETCORE_ENVIRONMENT=Development` 查看
