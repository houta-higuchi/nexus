# IAM 与现有宿主兼容基线

[框架入口](README.md) · [工单 01](../../../.scratch/dotnet-framework/issues/01-baseline.md) · [IAM 设计](../../../docs/iam/login/design.md) · [部署指南](../../../docs/iam/login/deployment.md)

以本地 main 的 `ac45f345f926740506ed38c173db2ba7cbade874` 为准。其第二父提交为结构集成版本 `b067117`。二者的后端差异仅为 RecoveryBrowserTests 适配 Vben 弹窗。框架集成起点 `38066fd` 在此基础上加入已批准的规格与文档。

## 工程与部署

冻结时 [Nexus.slnx](../../Nexus.slnx) 有 16 个项目、25 条直接项目引用。项目名与程序集名相同。除下列宿主和 `framework/src/Nexus.Bff` 外，IAM 项目统一以 `Nexus.Iam.` 开头。

- `modules/iam/src` 包含 Domain.Shared、Domain、Application.Contracts、Application、EntityFrameworkCore、HttpApi 六层。
- `modules/iam/test` 包含 TestBase、Domain.Tests、Application.Tests、EntityFrameworkCore.Tests、IntegrationTests。

| 宿主项目目录 | 外部依赖与行为 |
|---|---|
| [services/src/Nexus.DbMigrator](../../services/src/Nexus.DbMigrator/README.md) | PostgreSQL 16，空库迁移、初始化与重复执行。首次提供管理员密码、两个站点地址和独立客户端密钥。 |
| [services/src/Nexus.AuthServer](../../services/src/Nexus.AuthServer/README.md) | 同一数据库，Issuer、SSO 页面、签名与加密证书、独立密钥目录，登录成功提交后写 Cookie。 |
| [services/src/Nexus.Iam.HttpApi.Host](../../services/src/Nexus.Iam.HttpApi.Host/README.md) | 同一数据库、认证中心 HTTPS 会话校验、安全审计清理，默认保留 90 天。 |
| [gateways/src/Nexus.WebGateway](../../gateways/src/Nexus.WebGateway/README.md) | IAM 与 File 分站运行，Redis 7、站点页面和密钥、各自客户端配置、Issuer。IAM 转发到内部 API，File 不继承 IAM 代理。 |

[迁移目录](../../modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/) Git 树为 `fbd7c1d04bcdcaef49a3031830db5253c960b061`。保留 Initial、UnifiedSessions、UniqueUserContacts、ApplicationRegistration、SessionDevice 五次迁移及设计文件，IamDbContextModelSnapshot.cs 的 Git 对象为 `b44b5cbccb5d90480eec5a52a66624e1e42f8eaa`。用 PersistenceTests 检查当前模型无待迁移差异，用 BootstrapTests 检查真实空库和重复初始化。

## 公开契约与路由

[应用契约](../../modules/iam/src/Nexus.Iam.Application.Contracts/README.md) 以远程服务 Iam 发布以下五组接口。路径相对 `/api/iam/`，共 23 个操作。保留 [控制器](../../modules/iam/src/Nexus.Iam.HttpApi/Controllers/) 中的路由约束、查询参数和 JSON 请求体。登录、会话生命周期、个人资料、安全历史契约只供本地调用。

| 接口 | HTTP 方法及路径 |
|---|---|
| IUserAppService | GET、POST users，PUT、DELETE users/{id:guid}，PUT users/{id:guid}/active、unlock、password、roles，POST users/{id:guid}/force-logout |
| IRoleAppService | GET、POST roles，GET roles/permissions，PUT、DELETE roles/{id:guid} |
| IRegistrationAppService | GET、POST applications 和 clients，PUT applications/{code} 和 clients/{id}，POST clients/{id}/rotate |
| ISessionAppService | GET sessions |
| IAuditAppService | GET audit |

- 列表查询使用 page，用户另有 userName 和 pageSize，审计另有 requestId。用户和会话返回 total 与 items，其他列表返回数组。仅创建与轮换客户端时返回密钥。保留无正文的 204。
- IAM.Access、File.Access 为应用准入。功能权限包括 IAM.Users、IAM.Roles、IAM.Applications、IAM.Clients、IAM.Sessions、IAM.Audit、File.Workbench。分配角色同时要求 IAM.Users 与 IAM.Roles。直接调用仍要检查权限。
- 管理 API 保留 401、403 和依赖故障 503。业务错误前缀为 `Nexus.Iam:`。InvalidRequest、Missing 分别映射到空 400、404。InvalidUser、InvalidRole、InvalidRegistration 返回带 code、message 的 400。DuplicateRecord、ConcurrencyConflict、LastAdministrator、DuplicateUser、DuplicateRole、ProtectedRole、DuplicateIdentifier 沿用管理端 409 映射。个人资料并发冲突保留 412。
- 保留授权码与 PKCE、`GET /connect/authorize`、`POST /connect/token`、`/auth/session`、`/auth/login`、`/auth/profile`、`/auth/logout` 及 OAuth 错误。网关保留 `/bff/login`、`/bff/callback`、`/bff/logout`、`/bff/backchannel-logout`、来源和防伪检查，Redis 不可用时返回 503 和 Cache-Control: no-store。
- IAM API 和认证中心各自生成一个 X-Correlation-Id。同次请求的审计 requestId 与响应一致。会话列表拒绝、强制下线拒绝与成功各有唯一事件，分别为 SessionQueryDenied、ForceLogoutDenied、ForceLogout。后续只允许经来源验证的内部调用传播关联值，外部提供的值仍须替换。跨宿主传播单独验收。

## 重跑专项

从 aspnet-core 执行，需 .NET 10 SDK、Docker 及隔离 PostgreSQL、Redis 镜像。下面检查宿主发布文件与项目引用启动的真实宿主。发布目录中的入口为同名 DLL。浏览器与发布产物启动按[最终复验](../../../.scratch/dotnet-framework/design.md#最终复验)另行执行。

```sh
dotnet restore Nexus.slnx
dotnet build Nexus.slnx -m:1 --no-restore
for csproj in services/src/*/*.csproj gateways/src/*/*.csproj; do
  name=$(basename "$csproj" .csproj)
  out="obj/baseline/publish/$name"
  dotnet publish "$csproj" -m:1 --no-restore -c Release -o "$out" || exit 1
  for ext in dll deps.json runtimeconfig.json; do test -s "$out/$name.$ext" || exit 1; done
done
dotnet test Nexus.slnx -m:1 --no-build --logger trx --results-directory obj/baseline/tests --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~ApplicationContractsTests|FullyQualifiedName~LoginPolicyTests|FullyQualifiedName~PersistenceTests|FullyQualifiedName~BootstrapTests|FullyQualifiedName~Direct_service_calls|FullyQualifiedName~AdminDevicesTests|FullyQualifiedName~AuthorizationTests|FullyQualifiedName~GatewayTests'
```

## 框架接入后的差异

[工单 17](../../../.scratch/dotnet-framework/issues/17-iam-integration.md) 以工单 13、14、15、16 全部合入的版本 e5dde5a 对照上面的冻结值。[IAM 集成测试说明](../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md) 列出各场景入口。

| 核对范围 | 框架接入后的行为与验证 |
|---|---|
| 工程与部署 | 解决方案增至 43 个项目。新增 26 个框架及其测试项目、1 个架构测试项目。原有项目和四个发布入口保留，IAM 仍按六层装配。架构检查读取项目引用、程序集引用与模块声明。 |
| 迁移与数据库 | 迁移目录及快照对象与冻结值相同。DbMigrator 经通用迁移入口初始化，业务宿主不自动迁移。数据库诊断分类移入 PostgreSQL 组件。PersistenceTests、BootstrapTests、DatabaseConstraintTests 验证模型、重复初始化、唯一约束、过滤和回滚。 |
| 管理 API | 五组 23 个操作仍通过显式控制器发布。原控制器上的权限标记移至契约。AdminFilter 和直接调用各自检查当前权限，拒绝事件只写一次。ArchitectureTests、PaginationTests、RoleTests 复核远程描述、参数、DTO、分页和联合权限。 |
| 错误与事务 | 管理接口沿用空 204、400、404 和带业务码的校验及冲突响应。ConcurrencyProtocolTests 对同类并发冲突验证管理 409 和个人资料 412。AuthServer 仍在认证前打开事务，登录失败记录和成功后写 Cookie 由 AdminLoginTests、ProtectionTests 验证。审计清理由周期任务调度，AuditCleanupTests 验证失败回滚和次日提交。 |
| 令牌与会话 | 会话校验及登出通知改用命名客户端，默认超时仍为 10 秒、4 秒。AuthorizationTests、RegistrationTests、AdminDevicesTests 验证 PKCE、刷新、客户端轮换、会话并发和强制退出。 |
| 双站点 | Redis 连接与密钥环由组件统一装配，站点、应用名和票据格式保留。连接串和密钥配置错误在启动阶段发现。GatewayTests、DataProtectionTests、TicketRenewalTests 分别验证来源和代理边界、旧票据与跨实例续期。运行时缓存故障仍返回 503 和 no-store。 |
| 关联与追踪 | 三个 Web 宿主只启用通用管道的关联、日志及外层异常处理。网关新增唯一的 X-Correlation-Id 响应头，默认各宿主独立生成。启用[双向 TLS](../../gateways/src/Nexus.WebGateway/README.md#跨服务关联)后，可用网关返回的 ID 调用 `GET /api/iam/audit?requestId=<ID>` 查询 IAM 拒绝事件。需要 IAM.Audit。未经验证的上游不能指定审计关联值。 |
