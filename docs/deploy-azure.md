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

数据层说明：当前项目使用 SQLite，容器重建后数据会丢失，演示阶段可以接受；需要持久化时按第 6 节切换 Azure SQL，不要把 SQLite 挂到 Azure Files。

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

# 3.5 先生成密钥，并临时开启 ACR 管理员账号用于首轮拉取镜像
JWT_KEY=$(openssl rand -base64 48)
ADMIN_PASSWORD=$(openssl rand -base64 24)
az acr update -n $ACR --admin-enabled true
ACR_PASSWORD=$(az acr credential show -n $ACR --query "passwords[0].value" -o tsv)

# 3.6 创建容器应用（外部入口，容器端口 8080）
#     密钥、注册表凭据必须和 create 一起给：
#     - 没有 Jwt__SigningKey 时 JwtOptions.ValidateOnStart 会让首个 revision 启动失败
#     - 没有 ACR 凭据时镜像拉不下来，同样起不来
#     - 必须 Production：Development 会注册无鉴权的 /api/dev/*
az containerapp create -n $APP -g $RG \
  --environment $ENVNAME \
  --image $ACR.azurecr.io/maintenance-api:v1 \
  --registry-server $ACR.azurecr.io \
  --registry-username $ACR \
  --registry-password "$ACR_PASSWORD" \
  --secrets "jwt-signing-key=$JWT_KEY" "bootstrap-admin-password=$ADMIN_PASSWORD" \
  --target-port 8080 \
  --ingress external \
  --min-replicas 0 --max-replicas 1 \
  --env-vars \
    ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:8080 \
    "ConnectionStrings__Default=Data Source=/app/data/maintenance.db" \
    Jwt__Issuer=Maintenance.Api \
    Jwt__Audience=Maintenance.Api.Client \
    Jwt__ExpiryMinutes=60 \
    Jwt__SigningKey=secretref:jwt-signing-key \
    Bootstrap__AdminUsername=admin \
    Bootstrap__AdminPassword=secretref:bootstrap-admin-password \
    Seed__DemoUsers=false \
    ForwardedHeaders__Enabled=true

echo "初始管理员：admin / $ADMIN_PASSWORD （只显示这一次，请立即保存）"

# 3.7 拉取镜像改为系统托管身份，并关闭 ACR 管理员账号
az containerapp identity assign -n $APP -g $RG --system-assigned
PRINCIPAL_ID=$(az containerapp identity show -n $APP -g $RG --query principalId -o tsv)
ACR_ID=$(az acr show -n $ACR -g $RG --query id -o tsv)
az role assignment create --assignee $PRINCIPAL_ID --scope $ACR_ID --role AcrPull

# 角色授权需要 1~3 分钟传播；若此时拉取仍失败，等待后再重启 revision：
#   az containerapp revision restart -n $APP -g $RG --revision $(az containerapp revision list -n $APP -g $RG --query "[0].name" -o tsv)
az containerapp registry set -n $APP -g $RG --server $ACR.azurecr.io --identity system
az acr update -n $ACR --admin-enabled false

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

## 4. 数据持久化（不要用 SQLite + Azure Files）

SQLite 依赖文件锁和 fsync，Azure Files（SMB）上的锁语义不可靠，容易出现 `database is locked` 甚至数据损坏；多副本时每个副本还会各写各的本地文件，数据直接分叉。

- **演示、可丢数据**：保持容器内 SQLite，限制 `--min-replicas 0 --max-replicas 1`，重建即重置
- **需要持久化**：按第 6 节切换到 Azure SQL（或 PostgreSQL），**不要**把 SQLite 挂到 Azure Files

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
| Development 接口 | compose 以 Production 运行，`/api/dev/*`、`/scalar/v1` 返回 404；`dotnet run` 的 Development 下可用 | **Production 下访问应返回 404** |
| 真实客户端 IP | 直连，按连接 IP 计 | `ForwardedHeaders__Enabled=true`，限流与审计使用 `X-Forwarded-For` 中的真实 IP |
| 数据库 | 命名卷 `maintenance-data` 持久化（仅演示） | 演示用容器内 SQLite；持久化必须切 Azure SQL |

本地验证命令示例（先 `cp .env.example .env` 并填写 `JWT_SIGNING_KEY`，再 `docker compose up -d --build`）：

```bash
# 等待健康检查通过
docker compose ps

curl -i http://localhost:65532/health
curl -i http://localhost:65532/health/ready

curl -i -X POST http://localhost:65532/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"employee","password":"Employee#123"}'

# compose 是 Production：下面两个必须 404
curl -s -o /dev/null -w '%{http_code}\n' -X POST 'http://localhost:65532/api/dev/seed?count=1'
curl -s -o /dev/null -w '%{http_code}\n' http://localhost:65532/scalar/v1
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
- **Cloudflare Tunnel**：本地 compose 起服务后用 `cloudflared tunnel --url http://localhost:65532` 获得临时公网 HTTPS 地址，适合录屏演示。注意本地 compose 为了验收开启了 `Seed__DemoUsers=true`（固定测试密码），公网暴露前必须关闭并改用 Bootstrap 管理员。

## 9. 云端 URL

部署完成后把实际地址填写到这里：

- 接口地址：`https://<fqdn>`（待补）
- 健康检查：`https://<fqdn>/health`（待补）
- 接口文档：Production 下不暴露 Scalar；需要时在本地 `ASPNETCORE_ENVIRONMENT=Development` 查看
