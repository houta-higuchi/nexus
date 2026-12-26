# Nexus .NET 后端

新模块从 [Nexus Framework](docs/framework/README.md) 开始。可先按[快速入门](docs/framework/getting-started.md)运行隔离的商品与分类示例，或按[测试说明](docs/testing.md)复验已有宿主。

以下项目均在 [Nexus.slnx](Nexus.slnx) 中。各项目文档的命令从本目录执行。

| 项目 | 类型 | 何时查看 |
| --- | --- | --- |
| [Nexus.DbMigrator](services/src/Nexus.DbMigrator/README.md) | 控制台 | 创建或升级数据库、初始化管理员、离线恢复 |
| [Nexus.AuthServer](services/src/Nexus.AuthServer/README.md) | Web 宿主 | 统一登录、门户、个人中心、令牌和会话 |
| [Nexus.File.Application](modules/file/src/Nexus.File.Application/README.md) | 类库 | 业务用例编排 |
| [Nexus.File.Application.Contracts](modules/file/src/Nexus.File.Application.Contracts/README.md) | 类库 | 文件管理公开契约 |
| [Nexus.File.Domain](modules/file/src/Nexus.File.Domain/README.md) | 类库 | 领域规则和存储接口 |
| [Nexus.File.Domain.Shared](modules/file/src/Nexus.File.Domain.Shared/README.md) | 类库 | 共享领域定义 |
| [Nexus.File.EntityFrameworkCore](modules/file/src/Nexus.File.EntityFrameworkCore/README.md) | 类库 | FileDbContext、独立迁移及快照 |
| [Nexus.File.HttpApi](modules/file/src/Nexus.File.HttpApi/README.md) | 类库 | 显式控制器 |
| [Nexus.File.Storage](modules/file/src/Nexus.File.Storage/README.md) | 类库 | 存储提供程序适配 |
| [Nexus.File.Application.Tests](modules/file/test/Nexus.File.Application.Tests/README.md) | 测试 | 应用层装配 |
| [Nexus.File.Domain.Tests](modules/file/test/Nexus.File.Domain.Tests/README.md) | 测试 | 领域层装配 |
| [Nexus.File.EntityFrameworkCore.Tests](modules/file/test/Nexus.File.EntityFrameworkCore.Tests/README.md) | 测试 | 模型与快照 |
| [Nexus.File.IntegrationTests](modules/file/test/Nexus.File.IntegrationTests/README.md) | 测试 | 宿主启动和独立迁移 |
| [Nexus.File.HttpApi.Host](services/src/Nexus.File.HttpApi.Host/README.md) | 宿主 | File API |
| [Nexus.File.Worker](services/src/Nexus.File.Worker/README.md) | 宿主 | 独立后台任务进程 |
| [Nexus.Iam.HttpApi.Host](services/src/Nexus.Iam.HttpApi.Host/README.md) | Web 宿主 | 用户、角色、应用、客户端、会话和审计 API |
| [Nexus.WebGateway](gateways/src/Nexus.WebGateway/README.md) | Web 宿主 | 启动 IAM 或 File 站点、配置 HTTPS 和代理目标 |
| [Nexus.Application.Contracts](framework/src/Nexus.Application.Contracts/README.md) | 纯 .NET 类库 | 新列表的分页输入、排序白名单和 total/items 结果 |
| [Nexus.Application.Contracts.Tests](framework/test/Nexus.Application.Contracts.Tests/README.md) | 测试 | 分页边界、排序和 JSON 契约 |
| [Nexus.Application](framework/src/Nexus.Application/README.md) | 类库 | 只读与 CRUD 服务、强类型分页、模块输出映射 |
| [Nexus.Application.Tests](framework/test/Nexus.Application.Tests/README.md) | 测试 | 直接调用授权、领域写入和 SQL 投影 |
| [Nexus.BackgroundWorkers](framework/src/Nexus.BackgroundWorkers/README.md) | 类库 | 周期任务调度、取消与独立工作单元 |
| [Nexus.BackgroundWorkers.Tests](framework/test/Nexus.BackgroundWorkers.Tests/README.md) | 测试 | 可控时间、作用域释放和失败恢复 |
| [Nexus.Core](framework/src/Nexus.Core/README.md) | 纯 .NET 类库 | 从 User-Agent 文本提取浏览器名称 |
| [Nexus.Core.Tests](framework/test/Nexus.Core.Tests/README.md) | 测试 | 独立验证浏览器标记与未知值 |
| [Nexus.DataProtection](framework/src/Nexus.DataProtection/README.md) | 类库 | 加载密钥环证书和隔离各宿主的票据 |
| [Nexus.DataProtection.Tests](framework/test/Nexus.DataProtection.Tests/README.md) | 测试 | 验证启动校验和临时密钥替换 |
| [Nexus.Domain.Shared](framework/src/Nexus.Domain.Shared/README.md) | 纯 .NET 类库 | 错误资源查找、格式参数和回退 |
| [Nexus.Domain.Tests](framework/test/Nexus.Domain.Tests/README.md) | 测试 | 错误消息和 ABP 领域约定 |
| [Nexus.EntityFrameworkCore](framework/src/Nexus.EntityFrameworkCore/README.md) | 类库 | 注册上下文、默认聚合仓储与业务映射 |
| [Nexus.EntityFrameworkCore.PostgreSql](framework/src/Nexus.EntityFrameworkCore.PostgreSql/README.md) | 类库 | 按上下文启用 PostgreSQL |
| [Nexus.EntityFrameworkCore.Tests](framework/test/Nexus.EntityFrameworkCore.Tests/README.md) | 测试 | 验证聚合读写和多上下文配置隔离 |
| [Nexus.HttpApi](framework/src/Nexus.HttpApi/README.md) | 类库 | 显式控制器、标准服务约定发布与错误处理 |
| [Nexus.HttpApi.Tests](framework/test/Nexus.HttpApi.Tests/README.md) | 测试 | 核对实际路由、API 描述、绑定和状态码 |
| [Nexus.HttpClients](framework/src/Nexus.HttpClients/README.md) | 类库 | 出站 HTTP 的命名客户端、超时、脱敏和受信关联 |
| [Nexus.HttpClients.Tests](framework/test/Nexus.HttpClients.Tests/README.md) | 测试 | 验证出站配置、头隔离和失败处理 |
| [Nexus.Redis](framework/src/Nexus.Redis/README.md) | 类库 | 按需加载 Redis 连接、验证配置和探测可用性 |
| [Nexus.Redis.Tests](framework/test/Nexus.Redis.Tests/README.md) | 测试 | 验证 Redis 连接与健康检查 |
| [Nexus.Observability](framework/src/Nexus.Observability/README.md) | 类库 | 统一注册、原生埋点、脱敏与 OTLP 故障诊断 |
| [Nexus.Observability.Tests](framework/test/Nexus.Observability.Tests/README.md) | 测试 | 配置、出口白名单、采集故障与恢复 |
| [Nexus.AspNetCore](framework/src/Nexus.AspNetCore/README.md) | 类库 | 普通启动器、请求日志、关联与异常边界 |
| [Nexus.AspNetCore.Tests](framework/test/Nexus.AspNetCore.Tests/README.md) | 测试 | 验证普通管道与受信证书 |
| [Nexus.Configuration.Nacos](framework/src/Nexus.Configuration.Nacos/README.md) | 类库 | 从 Nacos 加载服务启动配置，排查鉴权、超时和配置覆盖 |
| [Nexus.Bff](framework/src/Nexus.Bff/README.md) | 类库 | 排查回调、票据缓存、续期与跨应用登出 |
| [Nexus.Iam.Domain.Shared](modules/iam/src/Nexus.Iam.Domain.Shared/README.md) | 类库 | 共享定义 |
| [Nexus.Iam.Domain](modules/iam/src/Nexus.Iam.Domain/README.md) | 类库 | 领域规则与仓储接口 |
| [Nexus.Iam.Application.Contracts](modules/iam/src/Nexus.Iam.Application.Contracts/README.md) | 类库 | 远程服务契约 |
| [Nexus.Iam.Application](modules/iam/src/Nexus.Iam.Application/README.md) | 类库 | 应用服务 |
| [Nexus.Iam.EntityFrameworkCore](modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md) | 类库 | 定位 PostgreSQL 仓储、数据库映射和迁移 |
| [Nexus.Iam.HttpApi](modules/iam/src/Nexus.Iam.HttpApi/README.md) | 类库 | 管理 HTTP 接口 |
| [Nexus.Agent.TestBase](framework/test/Nexus.Agent.TestBase/README.md) | 测试控制台 | 发布并回放合成知识问答，核对 Agent、工具和用量 |
| [Nexus.Agent.Tests](framework/test/Nexus.Agent.Tests/README.md) | 测试 | 核对执行轮数、采样、敏感内容过滤与 HTTP 父子关系 |
| [Nexus.Sample.IntegrationTests](framework/test/Nexus.Sample.IntegrationTests/README.md) | 测试 | 从空库迁移到 Product CRUD 与 Category 只读 HTTP 的隔离样例 |
| [Nexus.TestBase](framework/test/Nexus.TestBase/README.md) | 测试类库 | ABP 模块作用域、配置与时钟替换 |
| [Nexus.TestBase.Tests](framework/test/Nexus.TestBase.Tests/README.md) | 测试 | 验证模块关闭和配置隔离 |
| [Nexus.Integration.TestBase](framework/test/Nexus.Integration.TestBase/README.md) | 测试类库 | 按需启动 PostgreSQL、Redis 和 Web 宿主 |
| [Nexus.Integration.TestBase.Tests](framework/test/Nexus.Integration.TestBase.Tests/README.md) | 测试 | 验证真实容器隔离和宿主关闭 |
| [Nexus.Iam.Domain.Tests](modules/iam/test/Nexus.Iam.Domain.Tests/README.md) | 测试 | 领域测试 |
| [Nexus.Iam.Application.Tests](modules/iam/test/Nexus.Iam.Application.Tests/README.md) | 测试 | 应用层测试 |
| [Nexus.Iam.EntityFrameworkCore.Tests](modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests/README.md) | 测试 | 持久化测试 |
| [Nexus.Architecture.Tests](test/Nexus.Architecture.Tests/README.md) | 测试 | 解决方案、源码、依赖、契约与发布检查 |
| [Nexus.Iam.IntegrationTests](modules/iam/test/Nexus.Iam.IntegrationTests/README.md) | 测试 | 运行专项测试或包含浏览器的全量回归 |

## 统一监测中心

按[接入与运行指南](../docs/framework/observability/deployment.md)配置现有宿主、独立 Worker 及监测平台。默认关闭远程导出。生产部署前核对[版本与授权边界](observability/README.md#版本与授权边界)。

## IAM 应用服务

IAM 业务类型按 [命名空间规则](docs/project-structure.md#命名空间) 跨层组织。用户契约、应用服务和领域类型使用 `Nexus.Iam.Users`，控制器和仓储实现分别使用 `Nexus.Iam.HttpApi.Users` 与 `Nexus.Iam.EntityFrameworkCore.Users`。引用项目时仍需遵守程序集边界。宿主、网关、BFF 和测试从各自项目名起步，例如 `Nexus.AuthServer.Authentication` 和 `Nexus.Iam.IntegrationTests.Fixtures`。

以创建用户为例，调用方依赖 [IUserAppService](modules/iam/src/Nexus.Iam.Application.Contracts/Users/IUserAppService.cs)。[UserController](modules/iam/src/Nexus.Iam.HttpApi/Controllers/Users/UserController.cs) 将 `POST /api/iam/users` 转发到注入的 `IUserAppService.CreateAsync`。[UserAppService](modules/iam/src/Nexus.Iam.Application/Users/UserAppService.cs) 实现该契约。HTTP 入口验证 Bearer 会话和操作权限，应用层也独立校验操作权限。

新增管理操作时，先在 [Application.Contracts](modules/iam/src/Nexus.Iam.Application.Contracts/README.md) 定义异步接口和 DTO，再实现应用服务和控制器。服务端通过 `GET /api/abp/api-definition?includeTypes=true` 提供接口描述。未来的 HttpApi.Client 可依赖契约项目并使用远程服务名 `Iam`。本地登录和令牌操作不对外发布。

## IAM 空环境初始化

完整启动顺序、配置清单与全量浏览器回归见[统一登录部署指南](../docs/iam/login/deployment.md)。

在 aspnet-core 目录使用 .NET 10 LTS（验证 SDK 10.0.107）、ABP 10.7.1、Docker Compose v2。开发容器仅监听本机，Redis 无密码，仅用于本地。首次创建 PostgreSQL 卷时注入 POSTGRES_PASSWORD，复用卷时保持原值。

```sh
docker compose up -d
docker compose exec postgres pg_isready -U postgres
docker compose exec redis redis-cli ping
dotnet build Nexus.slnx
dotnet test Nexus.slnx
dotnet run --project services/src/Nexus.DbMigrator
```

通过部署环境注入 ConnectionStrings__Default（本地数据库 nexus_iam，用户 postgres，默认端口 5432）。首次部署另需 AdminPassword（15～128 位）、IAM__Home 和 File__Home（两个不同的 HTTPS 源）、IAM__Secret 和 File__Secret（独立随机客户端密钥）。禁止提交凭据。回调路径为 /bff/callback，登出返回应用根路径。串行运行迁移程序，完成后撤下首次部署凭据。业务宿主不得执行迁移或种子初始化。

迁移完成后可执行 `dotnet run --project services/src/Nexus.Iam.HttpApi.Host` 启动 IAM API 宿主。为宿主注入同一 ConnectionStrings__Default 和 Issuer（认证中心 HTTPS 根地址，带尾斜线）。网关设置 IAM__Api 指向该宿主的 HTTPS 源。启用 IAM 管理代理时，网关需注入 `IAM__GatewayCredential`，IAM API 需注入 `Authorization__Gateway__Sha256`，详见[管理入口授权](../docs/iam/authorization/api-permission.md#iam-管理入口接入)。宿主须信任认证中心证书，并能访问 /auth/session。

## IAM 用户管理

网关在同源 /api/iam/users 转发访问令牌。后端独立校验 IAM 会话和当前 IAM.Users 授权。缺少有效凭据返回 401，无权返回 403。前端写请求携带 X-Nexus-CSRF（值 1）。管理员请求使用以下约定。

| 方法与路径（相对 /api/iam/users） | 请求与结果 |
| --- | --- |
| GET | userName 按用户名包含匹配，忽略大小写。page 从 1 开始，pageSize 默认 20，上限 100。返回 total 和 items，isLocked 表示仍在锁定期。 |
| POST | JSON 包含 userName、name、password，可选 email 和 phoneNumber。 |
| GET /{id} | 仅在[用户资料试点](../docs/iam/authorization/field-permission.md#用户资料试点)登记且获准时读取详情。 |
| PUT /{id} | 局部更新 userName、name、email、phoneNumber。省略项保留原值，获准的 email 和 phoneNumber 可用 null 清空，必填项不可清空。试点写入遵守字段白名单，越权整次返回 403。此操作不修改密码。 |
| PUT /{id}/active | JSON 字段 isActive 为布尔值。停用会撤销所有会话，启用后需重新登录。 |
| PUT /{id}/unlock | 清除登录锁定和失败次数，不改变启停状态。 |
| PUT /{id}/password | JSON 字段 password 为临时密码，须符合密码策略且不同于当前密码。撤销全部会话，保留锁定状态，下次登录必须改密。 |
| DELETE /{id} | 软删除并撤销会话。 |

写入成功返回 204，输入无效返回 400，用户不存在返回 404，唯一性或最后管理员冲突返回 409。ABP 需要非空邮箱，未填写时内部使用用户 ID 加 @nexus.invalid，API 映射为 null。升级前检查未删除用户中重复的规范化用户名、邮箱及非空手机号，处理冲突后再运行迁移。

## 最后一名系统管理员的离线恢复

仅限有部署和数据库访问权的运维人员。确认该用户是唯一启用的系统管理员，停止业务入口后通过受限环境临时注入 ConnectionStrings__Default 和新的 RecoveryPassword（15～128 个字符，避免常见弱密码）。执行 `dotnet run --project services/src/Nexus.DbMigrator -- recover-admin admin`，将末尾的 admin 替换为实际用户名。不要把口令写入命令行。此模式不执行迁移或种子初始化。

完成后立即撤下临时口令配置，恢复服务。通过安全渠道把临时密码交给管理员，下次登录需改密。旧会话失效。核查安全日志 OfflineAdminRecovery 中的执行账号和目标用户 ID。

管理接口在路由和服务入口复查当前操作权限。用户、角色、应用及客户端管理的业务校验错误（400）和业务冲突（409）返回 JSON 对象，包含稳定的 code 和本地化 message。错误码前缀为 `Nexus.Iam:`，重名使用 DuplicateUser、DuplicateRole 或 DuplicateIdentifier，管理员保护使用 LastAdministrator 或 ProtectedRole，数据库唯一冲突和并发修改分别使用 DuplicateRecord、ConcurrencyConflict。请求格式无效仍可能由框架直接返回 400。

## IAM 全局角色

角色与可选权限列表都接受 page 参数，从 1 开始，默认 1，每页最多 50 条。客户端逐页读取，直到返回不足 50 条。写入授权时可使用任意页的权限码。

同源 /api/iam/roles 使用与用户管理相同的认证和 CSRF 约定，要求 IAM.Access 和 IAM.Roles。

| 方法与路径（相对 /api/iam/roles） | 请求与结果 |
| --- | --- |
| GET | 返回角色数组，每项包含 id、name、permissions。 |
| GET /permissions | 返回可用权限码数组，应用访问权由已登记应用标识加 .Access 构成。 |
| POST | 提供 name（1～64 个字符）和 permissions（权限码数组，可为空）。 |
| PUT /{id} | 用 permissions 替换授权。角色名是 ABP 授权键，创建后固定。 |
| DELETE /{id} | 删除角色及对应授权。 |

PUT /api/iam/users/{id}/roles 另需 IAM.Users。提供 roles（角色名数组），空数组清空，重复项合并。未知角色或权限码返回 400。内置系统管理员角色不能删除或改写授权，移除角色、停用或删除用户时共用 PostgreSQL 事务锁。必须保留一名直接、全局、永久分配的有效管理员，否则返回 409。停用、已删除、处于锁定期或没有密码的成员不能接任。成功写入返回 204，变更写入 Identity 安全日志。角色授权取并集，OAuth Scope 不授予用户权限。每次请求通过 PostgreSQL 确认当前授权，无需 Redis 持有权限副本。

## 组织与人员

组织、岗位、当前组织角色分配、可代授角色、委派策略和机器角色列表采用统一分页契约。查询参数 `page` 从 1 开始，`pageSize` 默认 20，最大 100，不接受自定义排序。结果含授权范围内的总数 `total` 和当前页 `items`。调用方和管理端需同步升级。

组织管理员需要 `IAM.Access` 和显式分配的 `IAM.Organizations`。查询和调整人员任职还需要 `IAM.Users`。沿用用户管理的会话与 CSRF 约定。先备份并用 DbMigrator 执行 `OrganizationTree` 迁移。回退迁移会删除新增组织及任职数据，先导出保存。

| 方法与路径（相对 `/api/iam/organizations`） | 请求与结果 |
| --- | --- |
| GET | 按 id 排序。包含 id、name、kind、parentId、enabled、version。 |
| POST | 提交 name（1 至 100 个字符）、kind（1 至 32 个字符）和可选 parentId。 |
| PUT /{id}/parent | 提交 version 和 parentId，显式传 null 表示移至顶层。 |
| PUT /{id}/disable | 提交 version。有效子组织和成员必须先转移。 |
| GET /members/{userId} | 返回 userId、organizationIds、primaryId、positionIds 和 version。无任职时两个数组为空，主组织为 null。首次配置前版本为 0。 |
| PUT /members/{userId} | 提交 version、完整的 organizationIds 和 primaryId。清空任职时提交 [] 和 null。 |

成功写入返回 204。目标不存在返回 404。版本过期、成环、停用组织或任职约束冲突返回 409。通过 `/api/iam/audit` 查询组织变更，target 为组织或人员标识，before、after 为变更前后的版本与归属。

## 岗位授权与调动

备份后通过 DbMigrator 应用 `PositionTransfer` 迁移。存量人员的岗位集合初始为空。回退会移除岗位和任职关联，需先导出保存。下列操作要求 `IAM.Access`、`IAM.Organizations`、`IAM.Roles` 和 `IAM.Users`，沿用组织管理的会话与 CSRF 约定。

| 方法与路径（相对 `/api/iam/organizations`） | 请求与结果 |
| --- | --- |
| GET /positions | 返回 id、organizationId、name、roleIds、enabled、version。 |
| POST /positions | 提交 organizationId、name（1 至 100 个字符）和 roleIds。同一组织内岗位名称唯一。 |
| PUT /positions/{id}/roles | 提交 version 和完整 roleIds，空数组移除全部关联。禁止给本人任职的岗位增加角色。 |
| PUT /positions/{id}/disable | 提交 version。所有成员随后失去该岗位来源，历史岗位仍可查询。 |
| PUT /members/{userId}/transfer | 提交 membership（version、organizationIds、primaryId）及完整 positionIds。组织和岗位一起变更。禁止为本人新增岗位。 |

岗位不能授予系统管理员。岗位所属组织固定。调动只能选择目标组织集合中的有效岗位。重复提交过期版本返回 409，不新增重复任职。仅调用原组织任职接口时，保留仍在任组织的有效岗位并结束离开组织的岗位。通过 `/api/iam/audit` 查看岗位创建、角色变化、停用和人员调动的前后记录。

## 按组织分配角色

先停用旧版读写入口，备份后通过 DbMigrator 应用 `ScopedRoles` 和 [TemporaryGrants](modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md) 迁移，避免旧版本忽略有效期。回退会删除组织分配与撤销历史，需先导出。保留原有全局角色。管理接口要求 `IAM.Access`、`IAM.Users`、`IAM.Roles` 和 `IAM.Organizations`，沿用用户管理的会话与 CSRF 约定。

| 方法与路径（相对 `/api/iam/organizations/members/{userId}/roles`） | 请求与结果 |
| --- | --- |
| GET | 返回当前有效组织分配的 id、organizationId、roleId、reason、source、startsAt、endsAt、grantedBy、grantedAt、revokedBy、revokedAt。source 区分直接永久（Direct）和临时代理（Temporary）。 |
| GET /history | 按授予时间倒序查询全部组织分配，含未生效、已到期和已撤销记录。结果含 total 和 items，字段同当前分配，操作者为用户 ID。page 从 1 开始，pageSize 默认 20，最大 100。 |
| POST | 提交任职 version、organizationId、roleId 和 reason（1 至 200 字符）。临时代理还须同时提供 startsAt 和 endsAt，均为带时区的 ISO 8601 时间，最细精度为微秒。开始须早于结束，否则返回 400。二者均省略时永久有效。禁止向本人授予。系统管理员、重复永久分配、过期版本或无效任职返回 409。 |
| DELETE /{id} | 使用分配 id 撤销该来源，保留其他组织及全局分配。 |

任一临时分配从 startsAt 开始生效，到 endsAt 时立即失效。每次查询从数据库按服务端时间判断，无需清理任务或版本通知。同一组织和角色可以有多份独立临时分配，到期或提前撤销一份不影响其他来源。任职结束同步撤销相关分配，再次任职须重新授权。分配与撤销记录可在审计中查询 `ScopedRoleGranted` 和 `ScopedRoleRevoked`。变更主组织不会迁移授权。

具有 `IAM.Access` 的登录用户通过 `GET /api/iam/role-scopes` 查看自己的组织与权限。organizations 将有效任职的组织 ID 映射到组织名称，permissions 将权限码映射到组织 ID 数组，`[null]` 表示全局。查询参数 organizationId 只能选择本人有效任职，越界返回 409。选择只影响本次查看。结果描述组织边界，未接入行权限的旧管理入口仍仅认全局许可。

## 业务应用与 Web BFF 客户端

升级前备份数据库，排查 OpenIddictApplications 中的重复 ClientId 并处理冲突，再执行 DbMigrator。迁移增加唯一索引和可空的应用图标列。回退前导出新增图标数据，回退会删除该列。

业务应用和客户端分别在 IAM 的业务应用、OAuth 客户端页面管理。API 使用与用户管理相同的会话和 CSRF 约定。两个集合均支持 GET 列表（page 从 1 开始，每页 50 项）、POST 创建、PUT /{标识} 全量编辑。标识注册后固定。保存成功返回 204，生成密钥时返回 200。输入无效返回 400，标识冲突返回 409，目标不存在返回 404。

| 路径与权限 | JSON 字段 |
| --- | --- |
| /api/iam/applications，IAM.Applications | code 为字母开头的 1～64 位字母数字、下划线或短横线，name，home 为 HTTPS 首页，icon 可选 HTTPS 地址或 /icons/ 下的 svg、png、webp 图标，enabled 为布尔值。 |
| /api/iam/clients，IAM.Clients | clientId 为 1～100 位字母数字、下划线或短横线，application 为已登记的固定应用标识，name，callback，logout，scope 固定为 openid offline_access，enabled 为布尔值。 |

登录回调为客户端 HTTPS 源下精确的 /bff/callback，登出回调为该源根地址。仅开放机密客户端、授权码、S256 PKCE 与刷新。新增客户端和 POST /api/iam/clients/{clientId}/rotate 在响应的 secret 中一次性返回密钥，禁止写入日志。轮换后原密钥立即失效，请同步更新网关密钥。客户端停用独立生效，停用整个应用将阻止所属全部客户端授权、续期及后续受保护请求。管理动作写入身份安全日志。

接入流程见[网关配置](gateways/src/Nexus.WebGateway/README.md)。

## 在线会话和强制下线

GET /api/iam/sessions?page=1 需要 IAM.Sessions，每页 20 项，返回 total 和 items，按登录时间倒序展示在线设备。POST /api/iam/users/{id}/force-logout 需要 IAM.Users，使用网关写请求防伪头。成功返回 204，用户不存在返回 404。用户状态和密码不变。全量强制下线和禁用账号均在撤销统一会话的事务内撤销该用户的 OpenIddict 授权。已撤销的统一会话不能再用于受保护请求或刷新，原有客户端本地票据在下次请求时失效。安全日志记录 ForceLogout 或 ForceLogoutDenied，查询被拒时记录 SessionQueryDenied。

## 登录及操作审计

IAM API 宿主的 `GET /api/iam/audit` 校验当前会话、IAM.Access 和 IAM.Audit。请求可指定 `page`（从 1 开始，每页 20 条）与 `requestId`（精确匹配）。响应为按时间倒序的事件数组，包含 UTC 时间、操作者、对象、应用、IP、浏览器类别、事件、结果和关联请求 ID。未登录返回 401，缺少授权返回 403。撤权立即限制查询，保留已有记录。

同一入口支持用 decisionId 或 chainRequestId [检索委派链](../docs/iam/authorization/delegated-calls.md#检索委派链)，返回按时间正序排列的允许和拒绝事件。三个检索字段互斥。受管理委派限制时，普通列表和委派链检索均按原始用户及源、目标应用过滤委派事件。

认证中心、网关和 IAM API 宿主为外部请求生成唯一响应头 `X-Correlation-Id`，同一请求的安全记录共用该值。配置[网关和 IAM 的双向 TLS](gateways/src/Nexus.WebGateway/README.md#跨服务关联)可复用网关生成的关联值。IP、设备以宿主获得的信息为准，代理场景可能显示代理地址。离线恢复不包含 HTTP 上下文。查询不返回日志扩展字段或完整浏览器标识。

IAM API 宿主通过 [Nexus.BackgroundWorkers](framework/src/Nexus.BackgroundWorkers/README.md) 在启动时及之后每 24 小时清理一次 Nexus 登录与操作安全记录。每轮独立事务，失败后下一轮继续执行。默认保留 90 天，部署时通过环境变量 `Audit__RetentionDays` 设置正整数天数。过期删除不可恢复。

可按[部署说明](../docs/framework/configuration-center/deployment.md)为 IAM API 启用 Nacos，在服务文档中设置 `Audit:RetentionDays`，重启后生效。环境变量 `Audit__RetentionDays` 优先于远程值。默认关闭接入，浏览器禁止访问 Nacos。

## 管理委派

平台管理员通过 `GET /api/iam/delegations/{id}` 读取指定人员的委派，通过同一路径的 PUT 提交完整配置。入口要求 IAM.Users、IAM.Roles 及直接的系统管理员资格。首次读取版本为 0，之后按返回的 version 保存。系统管理员与管理委派不能兼任，已有委派的账号不能作为系统管理员接班人。旧版本冲突返回 409，需重新读取。请求体示例如下，空数组表示该项无可管理对象。

```json
{
  "version": 0,
  "userIds": ["00000000-0000-0000-0000-000000000001"],
  "organizationIds": ["00000000-0000-0000-0000-000000000002"],
  "roleIds": [],
  "assignableRoleIds": ["00000000-0000-0000-0000-000000000003"],
  "applications": [],
  "policyIds": [],
  "startsAt": "2027-01-01T00:00:00Z",
  "endsAt": "2027-02-01T00:00:00Z"
}
```

先设置委派范围，再授予办理操作所需的 IAM 功能。范围只收窄已有权限。未设置过委派的人员沿用原有管理权限。起止时间均为空表示长期有效，指定时间时按前闭后开区间生效。到期保留限制。撤销全部管理范围时提交六组空数组并收回管理功能。参见[管理边界](../docs/iam/authorization/domain-model.md#管理边界)与[迁移说明](modules/iam/src/Nexus.Iam.EntityFrameworkCore/README.md#管理委派)。

管理端用 `GET /api/iam/roles/assignable?page=1` 获取可代授角色名称和 ID，维护角色仍通过 `GET /api/iam/roles` 查询。平台管理员用 `GET /api/iam/delegations/policies?page=1` 获取共享策略 ID、名称和所属应用。两者使用[统一分页契约](#组织与人员)。代授要求 IAM.Users、IAM.Roles 及 IAM.Organizations，权限、目标、期限、版本通过校验后调用[组织角色](#按组织分配角色)接口。含 IAM 内置管理权限的角色不能作为受委派人员代授的业务角色。
