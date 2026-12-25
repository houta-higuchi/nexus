# 统一身份认证技术设计

[需求与默认策略](requirements.md) · [领域模型](domain-model.md) · [实施计划](tasks.md)

## 部署与依赖

| 部署单元 | 责任 |
| --- | --- |
| `apps/sso` + `services/src/Nexus.AuthServer` | 登录页、门户、个人中心与认证中心同源部署。认证中心负责身份验证、统一会话、授权码和令牌签发。 |
| `apps/iam-admin`、`apps/file-admin` | Vue 3、TypeScript、Vben Admin、Ant Design Vue。各用独立域名，静态路由根据权限码筛选菜单与按钮。 |
| `gateways/src/Nexus.WebGateway` | 统一 ASP.NET Core + YARP 网关。复用 `framework/src/Nexus.Bff`，每个站点独立配置客户端并校验主机名和端口，代管令牌、会话及 API 转发。 |
| `services/src/Nexus.Iam.HttpApi.Host` | 用户、角色、权限、应用、客户端和审计 API，与 AuthServer 复用 IAM 模块及数据库。 |
| `services/src/Nexus.DbMigrator` | 单独执行 EF Core Code First 迁移和 ABP Data Seed。业务宿主启动时不迁移。 |

后端路径相对 `aspnet-core/`。采用 C#、.NET 10 LTS、ABP 10.7.1 和 OpenIddict Server 7.7.0。使用 `Nexus.slnx`、`global.json`、`Directory.Build.props`、`Directory.Packages.props` 和 `.editorconfig` 统一工程配置。

IAM 按[后端规范](../../../aspnet-core/AGENTS.md)拆分为 Domain.Shared、Domain、Application.Contracts、Application、EntityFrameworkCore 和 HttpApi。每个项目通过 ABP 模块和 `[DependsOn]` 声明依赖。Application.Contracts 定义用户、角色、应用与客户端注册、会话、审计五组 `IApplicationService` 接口及 DTO。Application 实现业务操作，HttpApi 控制器实现同一接口并通过接口注入应用服务。后续 HttpApi.Client 可复用契约，当前未引入客户端代理。登录、会话生命周期、个人资料、安全历史另有四个仅供可信宿主使用的应用服务契约，契约和实现均通过 `[RemoteService(false)]` 禁用远程发布。

[应用契约](../../../aspnet-core/modules/iam/src/Nexus.Iam.Application.Contracts/README.md) 将用户、角色、业务应用及客户端的创建和更新输入分别定义。[应用层](../../../aspnet-core/modules/iam/src/Nexus.Iam.Application/README.md) 通过 IAM 模块的 Mapperly 映射生成只读业务应用输出。管理端与门户复用列表项，登录解析仅返回应用标识、名称、图标和启用状态。用户与会话列表使用 `PageResultDto<T>`，对外保留 `total`、`items`。密码和客户端密钥字段禁用自动审计，密钥只在创建和轮换时返回。

管理操作的全部权限要求在应用契约方法声明一次。HTTP 入口与应用服务分别复核，缺失声明时拒绝。强制下线和管理会话查询的拒绝事件独立提交。用户、角色与应用注册的管理成功事件随业务事务提交，事务回滚时一并撤销。普通操作审计和请求日志不重复写入安全事件。

个人资料、在线设备和近期登录记录以认证中心验证的用户身份为准，应用层复核归属。管理员查看全部会话和审计记录分别需要 `IAM.Sessions` 和 `IAM.Audit`。管理端列表通过本地服务复用授权、查询及结果映射。IAM API 宿主调度审计清理，安全历史服务在宿主的工作单元内按保留期执行删除。

认证中心完成协议和防伪校验后，调用 `ILoginAppService`。领域层 `LoginManager` 负责账号状态、密码、应用准入、强制改密和登录失败策略。应用服务记录审计，成功时调用 `SessionManager` 创建统一会话，通过 DTO 返回结果。认证中心提交事务后写入 Cookie。用户、角色及应用注册的核心规则分别由 `UserAccountManager`、`RoleManager` 和 `ApplicationManager` 维护，应用层校验操作权限并编排用例。

复用 Identity、OpenIddict、Permission Management、Setting Management、Audit Logging、EF Core 和分布式缓存，按需使用 Account。测试按 Domain.Tests、Application.Tests、EntityFrameworkCore.Tests 和 IntegrationTests 组织，共享测试基础设施位于 TestBase。

## 登录与返回

```mermaid
sequenceDiagram
    participant UI as 业务应用
    participant B as 同源 BFF
    participant A as AuthServer 与 SSO
    UI->>B: 获取当前用户
    B-->>UI: 未认证
    UI->>B: 发起登录并携带应用内路径
    B->>A: 浏览器跳转授权请求，携带 PKCE challenge
    alt 统一会话无效
        A->>A: 账号密码及必要的改密
    end
    A->>A: 检查客户端与用户的应用访问权
    A-->>B: 经浏览器回到登记的回调地址，携带 code 和 state
    B->>A: 后端使用 code、verifier 和客户端凭据换取令牌
    B->>B: 验证响应并创建应用会话
    B-->>UI: 设置会话 Cookie，返回原应用路径
```

1. 采用 OIDC 授权码模式和 S256 PKCE。BFF 按应用保存一次性授权上下文，绑定 state、nonce、PKCE verifier 和返回路径，验证回调、颁发者、受众与有效期。
2. 区分登记的 OAuth 回调地址与用户访问的应用内路径。前者精确匹配，后者仅允许当前应用内路径。前端在跳转前保存完整路由，包括查询参数与 hash，拒绝跨站返回。认证中心不得向未校验地址发送错误或令牌。
3. 已有统一会话时跳过重复凭据输入，仍检查目标授权。直接打开 SSO 时允许没有客户端上下文，登录后展示门户。非法授权请求不得降级成门户登录。
4. 各应用同源暴露 `/bff/login`、`/bff/callback`、`/bff/user`、`/bff/logout`，配置可信上游后才启用 `/api/*`。浏览器只持有当前站点的 HttpOnly、Secure 会话 Cookie。按回调方式配置 SameSite，对写操作及登出验证 CSRF。令牌不进入前端存储或 URL。
5. 网关隔离 Cookie、会话键、令牌缓存和后端目标。仅转发到运维配置的可信服务。后端验证令牌与当前权限，不能仅依赖前端路由或网关判断。

## 会话一致性

PostgreSQL 的 `nexus_iam` 保存身份、授权、客户端及持久化认证记录。按[会话安全决策](changes/0003-session-security.md)，PostgreSQL 是统一会话和权限的权威来源。Redis 仅缓存网关登录上下文标识、加密票据及索引。其他模块通过公开契约接入。

- 分别记录统一会话创建时间和最近有效用户活动。两个管理端收到可信按键或指针按下事件后调用 `POST /bff/activity`，每分钟最多一次。轮询及后台刷新不计入活动。空闲满 30 分钟或累计满 8 小时即失效。
- 按统一会话标识关联各应用会话。登出先使服务端会话失效，再通过 OIDC 后通道登出通知关联客户端清理本地会话。处理重复通知，通知延迟期间仍须拒绝已撤销会话。
- 账号禁用或强制下线时撤销关联会话及刷新授权。权限变更后下次受保护请求必须使用最新授权。仅依赖 JWT 到期或异步清缓存不足以满足 R16。无法确认访问资格时拒绝受保护操作，区分服务故障和无权限。
- 每次受保护请求均复核当前会话和权限。认证中心在 PostgreSQL 事务内对同一会话加行锁，串行处理撤销与续期。网关无法访问 Redis 或确认会话状态时返回 503。

## 新应用接入与运维

1. IAM 管理员注册业务应用，建立 Web BFF 客户端，登记可信回调、登出回调及最小 Scope，向目标角色授予应用访问权与功能权限。
2. 运维配置域名、TLS、网关路由和密钥，确保客户端不能指定任意代理目标。新应用对接同源 BFF，接入用户信息、权限码及应用切换。
3. 验证深链、跨域单点登录、无权访问、密钥轮换、客户端停用和统一登出。注册完成无需重新编译 AuthServer。
4. 首次部署幂等创建 admin、系统管理员、IAM 和 File、`iam-web` 与 `file-web`，[种子](../../../aspnet-core/services/src/Nexus.DbMigrator/Seeding/InitialSeed.cs)明确授予系统管理员首期九项权限。新功能和新增业务应用的访问权另行分配。初始密码、证书、密钥与地址从部署配置注入，重复初始化不得覆盖已轮换的凭据。受保护角色仍在时，重复初始化不会重建已交接并删除的初始账号。

开发期用 Docker Compose 启动 PostgreSQL 和 Redis，.NET 宿主通过 CLI 或 IDE 启动，Vue 应用分别用 pnpm 启动。首期不依赖 RabbitMQ。

## 密钥与身份恢复

- AuthServer 和 WebGateway 分别使用独立的 Data Protection 密钥环。同一服务各实例共享受限目录 `KeyDirectory`，通过部署注入的 `KeyCertificate` 加密密钥。网关另按站点隔离应用名。
- 管理员和普通用户统一使用账号密码认证。首次或重置后的强制改密完成后直接登录。
- 仅当最后一名启用的系统管理员无法登录时，授权运维人员关闭业务入口，临时注入恢复密码并通过 DbMigrator 的 `recover-admin` 命令恢复。撤下临时配置后核查 `OfflineAdminRecovery` 审计。下次登录必须改密。操作步骤见 `aspnet-core/README.md`。
