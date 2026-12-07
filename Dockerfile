# 多阶段构建：SDK 镜像编译发布，运行时镜像只带产物
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# 先只复制 csproj 并还原依赖，利用层缓存加速重复构建
COPY src/Maintenance.Api/Maintenance.Api.csproj src/Maintenance.Api/
RUN dotnet restore src/Maintenance.Api/Maintenance.Api.csproj

COPY src/Maintenance.Api/ src/Maintenance.Api/
RUN dotnet publish src/Maintenance.Api/Maintenance.Api.csproj \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# 容器内统一监听 8080，由 compose 或云平台映射到外部端口
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_NOLOGO=true \
    DOTNET_CLI_TELEMETRY_OPTOUT=true

# 健康检查需要 curl；安装后清理 apt 索引与缓存，避免镜像膨胀
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

# 数据目录交给内置非 root 用户 app（UID 1654）；
# 命名卷首次挂载时会继承该目录属主，避免 SQLite 写入权限问题。
RUN mkdir -p /app/data \
    && chown -R app:app /app/data

# 最小权限：不再以 root 运行
USER app

EXPOSE 8080

# 存活探针：进程能响应 /health 即视为健康
HEALTHCHECK --interval=15s --timeout=3s --start-period=20s --retries=3 \
    CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "Maintenance.Api.dll"]
