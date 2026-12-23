# Nexus.Iam.HttpApi.Host

ABP 模块入口为 [NexusIamHttpApiHostModule](NexusIamHttpApiHostModule.cs)。

IAM 管理 API 的 ASP.NET Core 宿主，供 IAM Admin 经 [WebGateway](../../../gateways/src/Nexus.WebGateway/README.md) 调用。[Program.cs](Program.cs) 装配 ABP、控制器和审计清理任务，管理接口调用 [应用服务](../../../modules/iam/src/Nexus.Iam.Application/README.md)。

宿主通过 [Nexus.BackgroundWorkers](../../../framework/src/Nexus.BackgroundWorkers/README.md) 注册 [AuditCleanupJob](BackgroundServices/AuditCleanupJob.cs)，在代码中固定启动即执行、每 24 小时执行和每轮独立事务。单个宿主串行执行，每轮创建新作用域。任务将当前 UTC 时间传给[本地安全历史服务](../../../modules/iam/src/Nexus.Iam.Application/Auditing/SecurityHistoryAppService.cs)。失败回滚并记录任务名和异常类型，下一次按原周期执行。多个实例各自调度。

[Nexus.HttpClients](../../../framework/src/Nexus.HttpClients/README.md) 的 Issuer 客户端默认超时 10 秒，禁用重定向和 Cookie，可用 `Nexus__HttpClients__Issuer__Timeout` 覆盖。仅向配置的 HTTPS 源保留会话校验所需的 Bearer 和服务端生成的关联 ID。

[通用外层管道](../../../framework/src/Nexus.AspNetCore/README.md)保留 AdminFilter 的拒绝记录与事务，默认忽略客户端指定的关联值。配置[网关双向 TLS](../../../gateways/src/Nexus.WebGateway/README.md#跨服务关联)后允许来自指定证书的请求沿用关联值。

## 启动

先运行 [DbMigrator](../Nexus.DbMigrator/README.md)，再启动 [AuthServer](../Nexus.AuthServer/README.md)。本宿主不在启动时执行数据库迁移。按[部署指南](../../../../docs/iam/login/deployment.md)注入以下配置，然后在 `aspnet-core/` 下执行构建与启动命令。

| 配置 | 说明 |
| --- | --- |
| `ConnectionStrings__Default` | 与认证中心共用的 IAM PostgreSQL 数据库。 |
| `Issuer` | 认证中心的 HTTPS 根地址，带尾斜线。宿主需信任其证书。 |
| `ASPNETCORE_URLS` | 内部 HTTPS 监听地址。TLS 证书通过 Kestrel 配置注入。网关的 `IAM__Api` 应指向此服务。 |
| `Audit__RetentionDays` | 审计保留天数，默认 90，必须为正整数。 |

```sh
dotnet build services/src/Nexus.Iam.HttpApi.Host/Nexus.Iam.HttpApi.Host.csproj
dotnet run --project services/src/Nexus.Iam.HttpApi.Host
```

## 路由与权限

[AdminFilter](../../../modules/iam/src/Nexus.Iam.HttpApi/Filters/AdminFilter.cs) 从 Bearer 令牌获取身份，调用认证中心的 `/auth/session?application=IAM` 复核会话，再检查当前有效权限。以下路径均以 `/api/iam` 开头。

| 路径 | 所需功能权限 |
| --- | --- |
| `/users` 及用户维护操作 | `IAM.Users` |
| `/users/{id}/roles` | 同时具备 `IAM.Users` 和 `IAM.Roles` |
| `/roles` | `IAM.Roles` |
| `/applications`、`/clients` | 分别为 `IAM.Applications`、`IAM.Clients` |
| `/sessions`、`/audit` | 分别为 `IAM.Sessions`、`IAM.Audit` |

接口字段和操作示例见[后端说明](../../../README.md)。缺少有效凭据返回 401，权限不足返回 403，认证中心不可用时返回 503。若通过网关写入时收到 403，还应检查本站 Origin 和 `X-Nexus-CSRF` 请求头。

## 验证

在 `aspnet-core/` 下执行。测试通过 Docker 启动隔离数据库。

```sh
dotnet test Nexus.slnx --filter 'FullyQualifiedName~UserManagementTests|FullyQualifiedName~Auditing'
```
