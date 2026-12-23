# Nexus.Iam.HttpApi.Host

ABP 模块入口为 [NexusIamHttpApiHostModule](NexusIamHttpApiHostModule.cs)。

IAM 管理 API 的 ASP.NET Core 宿主，供 IAM Admin 经 [WebGateway](../../../gateways/src/Nexus.WebGateway/README.md) 调用。[Program.cs](Program.cs) 装配 ABP、控制器和审计清理任务，管理接口调用 [应用服务](../../../modules/iam/src/Nexus.Iam.Application/README.md)。

[AuditCleanup](BackgroundServices/AuditCleanup.cs) 每次运行都创建独立的 [AuditCleanupJob](BackgroundServices/AuditCleanupJob.cs) 及其作用域。宿主启动时执行一次，此后每 24 小时执行一次。若 `Audit:RetentionDays` 无法转换为整数，宿主记录配置键和错误类别，跳过本次清理，避免原值进入异常和审计日志。任务在工作单元内调用本地安全历史服务，清理成功后完成工作单元。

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
| `/roles` | `IAM.Roles` |
| `/applications`、`/clients` | 分别为 `IAM.Applications`、`IAM.Clients` |
| `/sessions`、`/audit` | 分别为 `IAM.Sessions`、`IAM.Audit` |

接口字段和操作示例见[后端说明](../../../README.md)。缺少有效凭据返回 401，权限不足返回 403，认证中心不可用时返回 503。若通过网关写入时收到 403，还应检查本站 Origin 和 `X-Nexus-CSRF` 请求头。

## 验证

在 `aspnet-core/` 下执行。测试通过 Docker 启动隔离数据库。

```sh
dotnet test Nexus.slnx --filter 'FullyQualifiedName~UserManagementTests|FullyQualifiedName~AuditTests|FullyQualifiedName~Nacos'
```
