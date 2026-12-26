# Nexus.Iam.HttpApi.Host

ABP 模块入口为 [NexusIamHttpApiHostModule](NexusIamHttpApiHostModule.cs)。

IAM 管理 API 的 ASP.NET Core 宿主，供 IAM Admin 经 [WebGateway](../../../gateways/src/Nexus.WebGateway/README.md) 调用。[Program.cs](Program.cs) 装配 ABP、控制器和审计清理任务，管理接口调用 [应用服务](../../../modules/iam/src/Nexus.Iam.Application/README.md)。启用 IAM 管理代理时，网关需注入 `IAM__GatewayCredential`，IAM API 需注入 `Authorization__Gateway__Sha256`，详见[管理入口授权](../../../../docs/iam/authorization/api-permission.md#iam-管理入口接入)。

宿主通过 [Nexus.BackgroundWorkers](../../../framework/src/Nexus.BackgroundWorkers/README.md) 注册 [AuditCleanupJob](BackgroundServices/AuditCleanupJob.cs)，在代码中固定启动即执行、每 24 小时执行和每轮独立事务。单个宿主串行执行，每轮创建新作用域。任务将当前 UTC 时间传给[本地安全历史服务](../../../modules/iam/src/Nexus.Iam.Application/Auditing/SecurityHistoryAppService.cs)。失败回滚并记录任务名和异常类型，下一次按原周期执行。多个实例各自调度。

监测服务在清理任务之前注册，退出时等待任务结束后再停止采集。按[任务监测说明](../../../framework/src/Nexus.BackgroundWorkers/README.md#任务监测)筛选 `nexus.job.name=AuditCleanupJob`，可查询整轮事务结果和耗时。

[Nexus.HttpClients](../../../framework/src/Nexus.HttpClients/README.md) 的 Issuer 客户端默认超时 10 秒，禁用重定向和 Cookie，可用 `Nexus__HttpClients__Issuer__Timeout` 覆盖。仅向配置的 HTTPS 源保留会话校验所需的 Bearer 和服务端生成的关联 ID。

[通用外层管道](../../../framework/src/Nexus.AspNetCore/README.md)保留 AdminFilter 的拒绝记录与事务，默认忽略客户端指定的关联值。配置[网关双向 TLS](../../../gateways/src/Nexus.WebGateway/README.md#跨服务关联)后允许来自指定证书的请求沿用关联值。

若 `Audit:RetentionDays` 无法转换为整数，任务在调用审计服务前中止本次清理，日志只包含任务名和异常类型。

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

## 可选的 Nacos 启动配置

[宿主模块](NexusIamHttpApiHostModule.cs)直接依赖 [Nexus.Configuration.Nacos](../../../framework/src/Nexus.Configuration.Nacos/README.md)。[IamHost.CreateAsync](Program.cs) 在装配 ABP 前完成加载。默认关闭，离线开发无需连接参数。

按组件说明从部署环境注入只读账号、密码和以下引导参数。使用部署环境的真实 Namespace ID。

```sh
export Nacos__Enabled=true
export Nacos__ServerUrl=https://config.example.org/nacos
export Nacos__NamespaceId=staging
export Nacos__Group=NEXUS
export Nacos__DataId=iam-api.json
```

在目标文档发布 `{"Audit":{"RetentionDays":7}}`，撤去同名的命令行和 `Audit__RetentionDays` 环境覆盖后重启。按键优先级从高到低为显式测试覆盖、命令行、环境变量、Nacos、本地应用配置文件、消费者默认值。合法文档缺少该键且无其他来源时，仍保留 90 天。启用后若取不到有效文档，宿主启动失败。

在隔离环境执行下方 Nacos 测试，核对宿主读到 7 且清理保留 6 天前、删除 8 天前的记录。运行中发布或断开不会改变已加载值。回退时先恢复必要的本地配置，再设置 `Nacos__Enabled=false` 并重启，核对审计保留期。缩短保留期前先确认数据保留要求，回退无法恢复已删除的记录。

## 路由与权限

[AdminFilter](../../../modules/iam/src/Nexus.Iam.HttpApi/Filters/AdminFilter.cs) 从 Bearer 令牌获取身份，调用认证中心的 `/auth/session?application=IAM` 复核会话，再检查当前有效权限。以下路径均以 `/api/iam` 开头。

| 路径 | 所需功能权限 |
| --- | --- |
| `/users` 及用户维护操作 | `IAM.Users` |
| `/users/{id}/roles` | 同时具备 `IAM.Users` 和 `IAM.Roles` |
| `/organizations`、`/organizations/{id}/parent`、`/organizations/{id}/disable` | `IAM.Organizations` |
| `/organizations/members/{userId}` | 同时具备 `IAM.Organizations` 和 `IAM.Users` |
| `/roles` | `IAM.Roles` |
| `/applications`、`/clients` | 分别为 `IAM.Applications`、`IAM.Clients` |
| `/sessions`、`/audit` | 分别为 `IAM.Sessions`、`IAM.Audit` |

接口字段和操作示例见[后端说明](../../../README.md)。缺少有效凭据返回 401，权限不足返回 403，认证中心不可用时返回 503。若通过网关写入时收到 403，还应检查本站 Origin 和 `X-Nexus-CSRF` 请求头。

## 授权缓存和变更通知

部署前应用 AuthorizationFreshness 迁移。可单独启用授权缓存和 RabbitMQ 通知。连接、开关、角色版本和回退步骤见[授权与角色查询](../../../../docs/iam/authorization/policy-engine.md#p1-应用与角色授权)。[发送作业](BackgroundServices/PermissionChangeJob.cs)只在启用通知时启动，授权查询不等待消息。

## 验证

在 `aspnet-core/` 下执行。测试通过 Docker 启动隔离数据库。

```sh
dotnet test Nexus.slnx --filter 'FullyQualifiedName~UserManagementTests|FullyQualifiedName~Auditing|FullyQualifiedName~Nacos'
```

## 后台任务证明

启用用户任务的提交或执行凭据时，宿主使用独立的 `Nexus.Iam.UserTasks` 密钥环。非 Testing 部署须提供受保护的共享密钥目录和证书，重启与副本切换时保持一致。详见[任务身份和重试](../../../../docs/iam/authorization/task-identity.md)。未配置用户任务时沿用既有宿主启动设置。
