# Nexus.Iam.Application.Contracts

## 远程服务契约

ABP 接口描述中的类型全名按业务划分，例如 `Nexus.Iam.Users.IUserAppService`。用户输入和输出同样使用 `Nexus.Iam.Users`，分页结果使用 `Nexus.Iam.Pagination`。从旧版模块根命名空间升级的 .NET 调用方需更新引用并重新编译。HTTP 路由和 JSON 字段保持兼容。

用户、角色、应用与客户端、在线会话、审计分别由 [IUserAppService](Users/IUserAppService.cs)、[IRoleAppService](Roles/IRoleAppService.cs)、[IRegistrationAppService](Registration/IRegistrationAppService.cs)、[ISessionAppService](Sessions/ISessionAppService.cs)、[IAuditAppService](Auditing/IAuditAppService.cs) 定义。

控制器和应用服务实现相同的接口。后续 HttpApi.Client 可直接引用该程序集，将接口绑定到远程服务 Iam。本次仅提供契约与服务端，未生成客户端。

[IManifestAppService](Manifests/IManifestAppService.cs) 提供清单发布、目录与历史查询、候选预检和单项覆盖。发布请求按 [OpenAPI](../../../../../docs/iam/authorization/openapi.yaml) 绑定完整 JSON。`IAM.Manifest.Publish` 仅标识发布协议的能力，不在角色权限中注册。

[IScopedRoleAppService](Roles/IScopedRoleAppService.cs) 提供按成员关系授予和撤销永久或临时角色、分页查询分配历史和查看本人组织范围。参见[组织角色接口](../../../../README.md#按组织分配角色)。

[IRoleAppService](Roles/IRoleAppService.cs) 的 GetFeaturesAsync 和 UpdateFeaturesAsync 按目标应用读取、替换角色的清单功能。GetOptionsAsync 依照当前委派分页检索[项目和工厂选项](../../../../../docs/iam/authorization/data-permission.md#业务选项与项目成员)。GetAsync 是受清单控制的共享详情，只返回标识和名称。参见[角色功能与共享详情](../../../../../docs/iam/authorization/api-permission.md#角色功能与共享详情)。

[IMandatoryPolicyAppService](Roles/IMandatoryPolicyAppService.cs) 按应用、模块、资源查询及替换[强制策略](../../../../../docs/iam/authorization/policy-engine.md#资源强制策略)。两个操作都要求 IAM.MandatoryPolicies，普通角色管理员不能创建或代授带此权限的角色。

## 内置权限

[IamPermissions](Permissions/IamPermissions.cs) 发布 IAM、File 的两个应用访问权和九个功能权限。[组织管理](Organizations/IOrganizationAppService.cs) 等接口在方法上用 [OperationPermission](../../../../framework/src/Nexus.Application.Contracts/README.md#操作权限) 声明全部必需权限。分配角色同时要求 IAM.Users 与 IAM.Roles。强制下线和会话查询声明各自的拒绝事件名。[IAdminOperationAccess](Authorization/IAdminOperationAccess.cs) 为本地授权接口，ExecuteEndpointAsync 复核实际端点并为当前执行绑定快照。RequireOperationAsync 只复用相同主体、租户及契约方法的快照，独立调用自行鉴权。RequireEndpointAsync 通过时返回本次校验使用的有效权限集，供预判端生成授权快照指纹，不对外序列化该集合。[IamPermissionDefinitionProvider](Permissions/IamPermissionDefinitionProvider.cs) 将 `IamPermissions.Names` 中的全部权限（含 `IAM.Organizations`）注册到 ABP 的 Nexus 组。普通权限由角色管理员显式分配，初始化不自动授予。动态注册的应用访问权由角色管理按应用代码生成。

[IAdminDecision](Authorization/IAdminDecision.cs) 是网关预判和服务复核在 IAM 内使用的本地决策接口。授权组件从可信上下文和实际声明取得参数，许可时返回本次有效权限集，缺少资格时返回空引用。它不发布为 HTTP 服务，也不接收前端提供的授权结果。

[只读计划](Authorization/IAdminReadPlan.cs)用于将一次已通过的端点授权转换为协议 1.0 的单个 Read 计划。调用方传入本次协商的能力。缺少该接口、缺能力或不能完整表达本地限制时拒绝服务阶段的决策。参见[用户服务决策](../../../../../docs/iam/authorization/integration.md#iam-用户服务决策)。

使用旧版 PermissionNames 或 InitialPermissions 的 .NET 调用方需引用本项目，改用 `Nexus.Iam.Permissions` 下的对应类型并重新编译。已有权限字符串保持不变。

## 按调用方查找 DTO

创建和更新分别使用独立的 Input。输出以 Dto 结尾。升级 .NET 调用方时按接口签名更新类型并重新编译。HTTP 调用方保持原请求格式，列表查询继续按原名称绑定查询参数。

| 业务 | 输入 | 输出 |
| --- | --- | --- |
| 用户与个人资料 | [用户输入](Users/Inputs/) 包括 CreateUserInput、UpdateUserInput 和单独的重置密码、个人改密输入 | [UserSummaryDto](Users/Outputs/UserSummaryDto.cs) 不含密码 |
| 角色 | [创建及更新](Roles/Inputs/) | [RoleSummaryDto](Roles/Outputs/RoleSummaryDto.cs) |
| 业务应用 | [创建及更新](Applications/Inputs/) | 管理列表和门户使用 [ApplicationSummaryDto](Applications/Outputs/ApplicationSummaryDto.cs)，登录解析使用 [LoginApplicationDto](Authentication/Outputs/LoginApplicationDto.cs) |
| OAuth 客户端 | [注册及更新](Registration/Inputs/) | [ClientSummaryDto](Registration/Outputs/ClientSummaryDto.cs) 不含密钥，创建与轮换才返回 [ClientSecretDto](Registration/Outputs/ClientSecretDto.cs) |
| 会话 | 受信任宿主从声明构造 [SessionIdentityInput](Sessions/Inputs/SessionIdentityInput.cs)，供会话校验与登出使用 | [DeviceSummaryDto](Sessions/Outputs/DeviceSummaryDto.cs) |
| 审计 | 请求 ID、页码 | [管理和个人历史输出](Auditing/Outputs/) 分别可见操作及个人登录结果 |

[UpdateUserInput](Users/Inputs/UpdateUserInput.cs) 的四参数构造函数表示提交全部四项。应用服务直调可用 `new UpdateUserInput { Name = "李四" }` 只改姓名。HTTP 客户端只发送需要写入的属性。省略保留原值，显式 null 检查写入权限与业务约束。[用户资料试点](../../../../../docs/iam/authorization/field-permission.md#用户资料试点)中邮箱和手机号可隐藏，.NET 端通过 JsonElement.ValueKind 区分 Undefined、Null 和 String。

[CreateRoleInput](Roles/Inputs/CreateRoleInput.cs) 在应用服务授权后校验。角色名去除首尾空白后须为 1 至 64 个字符，权限数组必填且允许为空数组。输入无效时沿用 HTTP 400 和 `Nexus.Iam:InvalidRole`。角色名创建后固定。[UpdateRoleInput](Roles/Inputs/UpdateRoleInput.cs) 的 `name` 字段仅为兼容旧请求保留，更新只修改权限。

用户和会话列表共用 [PageResultDto](Pagination/PageResultDto.cs)，沿用从 1 开始的页码、`total` 和 `items`。应用、客户端、角色和审计列表仍返回数组。

## 仅本地调用的应用契约

[登录](Authentication/ILoginAppService.cs)、[会话生命周期](Sessions/ISessionLifecycleAppService.cs)、[个人资料](Users/IProfileAppService.cs) 和 [安全历史](Auditing/ISecurityHistoryAppService.cs) 同样继承 IApplicationService。它们使用具名 DTO，标注 [RemoteService(false)]，不提供控制器或客户端代理。凭证属性禁用审计。

## 装配和验证

模块入口为 [NexusIamApplicationContractsModule](NexusIamApplicationContractsModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.Application.Contracts/Nexus.Iam.Application.Contracts.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~ApplicationContractsTests
```

角色功能的 GET 和 PUT 包含按清单贡献项设置的行范围，详见[角色范围设置](../../../../../docs/iam/authorization/data-permission.md#角色范围设置)。本地决策接口与执行入口支持传入选中组织。选中组织只能收窄，不代替当前主体与租户。

角色功能读取的 `policies` 返回同应用共享策略。写入时可附带一个 [RowPolicyInput](Roles/Inputs/RowPolicyInput.cs)，只引用已有策略时无需重传定义。条件组、变量和版本见[共享行策略](../../../../../docs/iam/authorization/data-permission.md#共享行策略)。
