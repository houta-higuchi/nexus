# 统一登录空环境部署与验收

## 准备环境

使用 .NET 10 SDK、Docker Compose v2、Node 24 和 pnpm 10.33.4。按[前端说明](../../../apps/README.md)设置 Node 和 Corepack，在 apps/sso、apps/iam-admin 和 apps/file-admin 各自根目录分别执行以下命令。两个管理端安装后确认 vendor/vben/internal/vite-config/dist/index.mjs 存在。

```sh
corepack pnpm install --frozen-lockfile
corepack pnpm typecheck
corepack pnpm build
```

下文命令均在 aspnet-core 目录运行。本地空环境使用独立的 Compose 项目名、未占用的 PG_PORT 和 REDIS_PORT，预先通过受限环境注入 POSTGRES_PASSWORD。重复使用同一项目会保留数据库卷。生产环境单独提供受保护的 PostgreSQL 16 和 Redis 7，避免暴露本地无密码 Redis。

```sh
dotnet build Nexus.slnx
docker compose up -d
docker compose exec postgres pg_isready -U postgres -d nexus_iam
docker compose exec redis redis-cli ping
```

## 配置与启动顺序

为 SSO、IAM、File 设置三个独立 HTTPS 域名，另设内部 IAM API 地址。为各 Web 进程设置 ASPNETCORE_URLS、ASPNETCORE_Kestrel__Certificates__Default__Path 和对应的 Password。确保浏览器与服务互信证书链。代理保留外部 Host、端口及可信来源 IP，认证中心必须能回访两个站点的 /bff/backchannel-logout。各根地址带尾斜线，Issuer 为 SSO 地址。只向对应服务注入所需配置。

| 进程 | 环境变量与约束 |
| --- | --- |
| DbMigrator | ConnectionStrings__Default 指向 nexus_iam。首次提供 AdminPassword（15～128 字符）、IAM__Home、File__Home 与独立随机的 IAM__Secret、File__Secret。 |
| AuthServer | 相同的 ConnectionStrings__Default、Issuer。SigningCertificate、EncryptionCertificate 为不同的 PFX 文件路径，密码分别配置为 SigningCertificatePassword、EncryptionCertificatePassword。 |
| IAM API | ConnectionStrings__Default、Issuer、Authorization__Gateway__Sha256。Audit__RetentionDays 默认 90 天。 |
| IAM 网关 | Site=IAM、Issuer、ConnectionStrings__Redis、IAM__Home、IAM__Secret、IAM__Api（内部 HTTPS 根地址）、IAM__GatewayCredential。见[管理入口授权](../authorization/api-permission.md#iam-管理入口接入)。 |
| File 网关 | Site=File、Issuer、ConnectionStrings__Redis、File__Home、File__Secret。内置工作台无需 File__Api。 |

启用 [HTTP 跨服务追踪](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md#跨服务追踪)时，分别配置各站点、IAM API 和 AuthServer 的服务名。网关代理和认证中心会话校验使用各自的双向 TLS 配置。客户端证书、私钥密码和接收端指纹均由部署环境提供。未配置时，各宿主仍可独立运行并生成自己的追踪标识。

AuthServer 与网关还需分别设置 KeyDirectory、KeyCertificate 和 KeyCertificatePassword。各服务副本共享本服务的受限密钥目录和加密证书，认证中心与网关的目录及证书分离。禁止使用 Testing 环境或把客户端密钥写入前端。

[Data Protection](../../../aspnet-core/framework/src/Nexus.DataProtection/README.md) 在启动时检查三项配置。KeyCertificate 指向带 RSA 私钥的 PFX，密码不能为空。如同时配置了 `Nexus__DataProtection__KeyDirectory`、`Nexus__DataProtection__KeyCertificate` 或 `Nexus__DataProtection__KeyCertificatePassword`，各项优先使用带前缀的值。滚动更新时保持目录、证书及 Site 大小写一致，确保原票据仍可读取。

先串行运行迁移程序，成功后撤下初始管理员密码。重复初始化不会重置已轮换的凭据。按下列顺序在独立进程中启动服务，webroot 指向构建产物。

```sh
dotnet run --project services/src/Nexus.DbMigrator
dotnet run --project services/src/Nexus.AuthServer -- --webroot="$PWD/../apps/sso/dist"
dotnet run --project services/src/Nexus.Iam.HttpApi.Host
Site=IAM dotnet run --project gateways/src/Nexus.WebGateway -- --webroot="$PWD/../apps/iam-admin/dist"
Site=File dotnet run --project gateways/src/Nexus.WebGateway -- --webroot="$PWD/../apps/file-admin/dist"
```

从 IAM 登录 admin，按提示更换密码。创建普通用户，分配含 IAM.Access 和 File.Access 的角色，另用角色授予 File.Workbench。管理员恢复与审计保留见[后端运维说明](../../../aspnet-core/README.md)。新增站点见[第三应用接入](third-client.md)。

## 自动化验收

保持 Docker 运行，安装 Google Chrome，确保本机具备可用的 ASP.NET Core HTTPS 开发证书。测试独立启动临时容器和随机端口上的宿主，无需连接上述部署实例。

```sh
dotnet dev-certs https --check
DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 dotnet test Nexus.slnx --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false
```

确认失败和跳过均为零。DeliveryTests 覆盖从管理员首次登录到撤权、停用与审计查询。FileSsoTests 覆盖双实例、双浏览器和延迟通知，PortalTests 与 ThirdClientTests 覆盖门户和新增站点。若网关返回 503，先检查 Redis 与 Issuer 连通性。写请求返回 403 时检查本站 Origin、X-Nexus-CSRF 和角色授权。详见[网关说明](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)和[认证中心说明](../../../aspnet-core/services/src/Nexus.AuthServer/README.md)。
