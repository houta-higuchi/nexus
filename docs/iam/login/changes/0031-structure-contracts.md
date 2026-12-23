# 0031 IAM 用例输入、输出与共享定义

## 变更背景

[工单 05](../../../../.scratch/dotnet-structure/issues/05-contracts.md) 基于 `c538495`。应用、客户端及角色共用创建与更新输入，应用和客户端的输入还充当查询结果。共享层混放了领域定义、分页默认值和浏览器解析。

## 变更内容与范围

在 IAM 内按业务和用例划分具名输入与输出，核对结果枚举、密码常量、分页默认值及浏览器解析的消费方，按业务拆分错误码。同步服务、控制器、宿主、测试和当前文档。

## 影响分析

按已评审方案调整公开 .NET 类型和签名，仓内调用方同步编译。保持 HTTP 方法、路由、参数绑定、JSON 字段（包括 total 和 items）、错误码、状态码及敏感字段行为。通过公开应用接口和程序集检查依赖方向，通过宿主 API 描述、隔离数据库 HTTP 集成测试核对兼容性、边界输入、审计和凭证。无新增跨模块依赖。

## 不涉及范围

不引入 Mapperly，不调整权限标识与准入规则、业务流程、数据库模型、前端或其他模块。保留现有分页协议。

## 实施结果

- 先在基线上通过真实宿主读取 ABP API 描述，新增的独立创建输入断言因缺少 CreateApplicationInput 失败。应用和客户端拆分后该测试通过。角色输入、其余 DTO 命名、共享定义和错误码各以临时静态检查先确认偏差，再逐项修正。
- 业务应用创建、更新、列表项在 Applications，注册接口和 OAuth 客户端契约在 Registration。管理列表与门户共用 ApplicationSummaryDto，登录解析单用 LoginApplicationDto，省去该流程不读取的 Home。用户创建与更新独立，创建密码不进入更新输入。角色输入分离，删除标志明确传递。用户、会话、审计和认证使用具名类型。SessionIdentityInput 表达受信任宿主提供的相同身份声明，由校验和登出共用。
- UserResult 由领域和本地资料契约共享，和 LoginOutcome 各归所属业务的 Enums。登录宿主也限制密码长度，使用 Domain.Shared 中的 PasswordLimits。分页默认值与注册查询页码上限移到应用层 PageLimits，保留仓储现有分页实现。浏览器解析由登录宿主和安全历史服务调用，移到 Application 的 Authentication。用户、角色、注册、通用错误分别声明，保留全部 12 个错误码及原本地化资源。
- 更新契约、共享层和应用层 README 及统一登录设计。实施范围与计划一致。使用旧版 .NET 类型名的调用方需更新引用并重新编译。HTTP 客户端沿用原请求格式。

## 验证

- Static Analysis 检查 15 个 Input、12 个业务输出 Dto 和 PageResultDto 的位置、命名空间、类型名、凭证审计标记，确认 Domain 和 Domain.Shared 无 Contracts 引用。对照基线的 12 个错误码常量。通过架构测试复核项目依赖、模块依赖、服务解析与接口发布。
- Integration Test 分别读取基线和 DTO 拆分后的 `/api/abp/api-definition?includeTypes=true`，以临时脚本将新类型名对应回原类型并展开原用户输入继承字段。5 个控制器的 23 个操作描述一致，19 份 IAM 类型的字段、可空和校验信息与原对应类型一致。保留 API 描述断言。旧格式 HTTP 请求覆盖缺少 enabled、空密码、空邮箱、越界分页、冲突状态与错误码中文消息、用户及会话 `total` 和 `items`、审计记录与客户端密钥保护。
- 在 aspnet-core 下构建全部 16 个项目，0 警告、0 错误。应用层 9 项、领域层 10 项、集成专项 26 项，共 45 项通过，0 失败、0 跳过。筛选未包含 EF 专项和浏览器测试，全量回归留给工单 10。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore
dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~UserManagementTests|FullyQualifiedName~RoleTests|FullyQualifiedName~RegistrationTests|FullyQualifiedName~AdminDevicesTests|FullyQualifiedName~ProtectionTests|FullyQualifiedName~Audit_requires_current_grant|FullyQualifiedName~Security_events_survive|FullyQualifiedName~Admin_must_replace|FullyQualifiedName~AuthorizationTests|FullyQualifiedName~Application.Tests|FullyQualifiedName~Domain.Tests' --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false
```
