# IAM 空环境初始化

在 aspnet-core 目录使用 .NET 10 LTS（验证 SDK 10.0.107）、ABP 10.7.1、Docker Compose v2。开发容器仅监听本机，Redis 无密码，仅用于本地。首次创建 PostgreSQL 卷时注入 POSTGRES_PASSWORD，复用卷时保持原值。

```sh
docker compose up -d
docker compose exec postgres pg_isready -U postgres
docker compose exec redis redis-cli ping
dotnet build Nexus.slnx
dotnet test Nexus.slnx
dotnet run --project services/Nexus.DbMigrator
```

通过部署环境注入 ConnectionStrings__Default（本地数据库 nexus_iam，用户 postgres，默认端口 5432）。首次部署另需 AdminPassword（15～128 位）、IAM__Home 和 File__Home（两个不同的 HTTPS 源）、IAM__Secret 和 File__Secret（独立随机客户端密钥）。禁止提交凭据。回调路径为 /bff/callback，登出返回应用根路径。串行运行迁移程序，完成后撤下首次部署凭据。业务宿主不得执行迁移或种子初始化。

迁移完成后可执行 `dotnet run --project services/Nexus.Iam.HttpApi.Host` 启动 IAM API 宿主。当前仅装配模块，无业务路由。
