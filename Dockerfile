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

RUN mkdir -p /app/data
COPY --from=build /app/publish .

EXPOSE 8080
ENTRYPOINT ["dotnet", "Maintenance.Api.dll"]
