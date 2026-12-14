# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
# 改动说明（2026-12-14 基础镜像抽离）：分享海报用的中文字体与 SkiaSharp 所需的
# fontconfig/freetype、Npgsql 探测 Kerberos 用的 libgssapi-krb5-2，已抽到公开基础镜像
# ghcr.io/openfindbearings/dotnet-aspnet-cjk（源码：openfindbearings/dotnet-aspnet-cjk）。
# 原因：这些系统包原先写在最终镜像里，且安装命令带 apt-get update，每次构建都会产生
# 新的层 digest，导致每次发版必须重新下载上百 MB，跨境链路一抖就卡几十分钟。
# 抽离后字体层固定在基础镜像中，节点缓存一次永久命中，业务镜像只构建、拉取自身层。
# 升级方式：基础镜像换新 tag（如 10.0.1 / 11.0）时同步改这里，勿依赖可被覆盖的浮动 tag。
FROM ghcr.io/openfindbearings/dotnet-aspnet-cjk:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["src/OpenFindBearings.Api/OpenFindBearings.Api.csproj", "src/OpenFindBearings.Api/"]
COPY ["src/OpenFindBearings.Application/OpenFindBearings.Application.csproj", "src/OpenFindBearings.Application/"]
COPY ["src/OpenFindBearings.Domain/OpenFindBearings.Domain.csproj", "src/OpenFindBearings.Domain/"]
COPY ["src/OpenFindBearings.Infrastructure/OpenFindBearings.Infrastructure.csproj", "src/OpenFindBearings.Infrastructure/"]
RUN dotnet restore "./src/OpenFindBearings.Api/OpenFindBearings.Api.csproj"
COPY . .
WORKDIR "/src/src/OpenFindBearings.Api"
RUN dotnet build "./OpenFindBearings.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./OpenFindBearings.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "OpenFindBearings.Api.dll"]