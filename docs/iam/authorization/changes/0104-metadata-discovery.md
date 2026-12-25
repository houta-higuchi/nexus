# 0104 自动发现与跨语言发布

## 变更背景

按[实施批准](0002-implementation.md)和[工单 04](../../../../.scratch/iam-authorization/issues/04-metadata-discovery.md)，.NET 模块应能从一次声明生成与其他语言等价的权限清单。运行服务没有默认发布权。

## 变更内容

沿用已有 Framework 分层。应用契约声明稳定 API、操作、功能与用途，资源声明逻辑字段。根据真实 HTTP 端点和持久化映射生成 1.0 清单，遗漏受控入口、分类、映射、字段上限或不支持的路由时拒绝。开发启动与部署共用首发协议。

## 变更范围

Framework 声明、端点发现与部署发布，隔离商品测试宿主及 IAM 协议验收，相关文档。

## 不涉及范围

不更改原商品示例及运行依赖，不发布生产商品服务，不创建非 .NET SDK，不改变 IAM 管理入口的路由、角色、数据执行或授权规则，不连接共享数据库。

## 影响分析

复用 OperationPermission 的契约解析和工单 01 的 HTTP 发布边界。宿主在适配边界提供映射，HTTP 组件不引用 EF Core。Framework 不依赖 IAM，发布需显式限定身份。未迁移模块仍按原链路运行。

## 验证边界

依[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)和工单验收条件确定以下入口。

- T01 对实际 ASP.NET Core 端点和实体映射调用公开发现入口，检查输出及无效声明拒绝，不能验证 IAM 发布资格。
- T02 通过公开发布、管理员目录与审计接口观察 .NET 和独立 JSON 的目录、重放及无权写入结果。仅使用隔离 PostgreSQL，不覆盖业务行级授权。
- T21 构建受影响工程并执行架构约束与专项回归，不能代替协议验收。

## 最终实施结果

已增加[契约声明](../../../../aspnet-core/framework/src/Nexus.Application.Contracts/README.md#权限清单声明)、[实体分类](../../../../aspnet-core/framework/src/Nexus.Domain.Shared/README.md#逻辑资源声明)、[宿主发现](../../../../aspnet-core/framework/src/Nexus.HttpApi/README.md#权限清单发现)与[发布客户端](../../../../aspnet-core/framework/src/Nexus.HttpClients/README.md#权限清单发布)。[接入说明](../registration.md#net-模块发现与发布)给出约束及同义 JSON。现有框架项目承担相应职责，没有新建独立组件、修改原商品示例或新增工程依赖。EF 映射由适配宿主枚举，框架只接收类型和已映射属性名。

本期自动发现针对使用功能权限的用户 HTTP 入口和显式读写白名单。其他协议能力仍按显式清单提交。没有给日常运行副本增加启动写入行为，开发宿主需显式调用相同的发布客户端。IAM 管理目录继续使用原契约声明与路由，未迁移存量权限。

### 回归过程

- [发现测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/MetadataDiscoveryTests.cs)先因缺少声明接口无法构建。首份发现结果与独立商品 JSON 一致后，复现缺少实体或属性仍生成清单、未分类实体触发空引用。补充全实体分类、字段映射和用途校验后均能拒绝。
- 补充 Minimal API 时，最初依赖 MVC 描述导致 13 个路由案例失败。分开读取契约和端点元数据，统一核对实际方法、参数约束、绑定类型、操作及用途。继承资源和只写用途测试先暴露缺少父资源声明，补充继承链、字段类型和独立写入上限。
- [协议验收](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/ManifestTests.cs)先因缺少发布客户端无法构建。接入后两个独立应用分别登记外部 JSON 和 .NET 发现结果，管理员读取的完整清单一致，重放返回 r1，未获准的运行身份返回 401。

### 验证结果

在 aspnet-core 下使用 DOTNET_PROCESSOR_COUNT=2 和单节点 MSBuild。仅使用本地隔离测试环境。

- `dotnet restore Nexus.slnx -m:1` 和 `dotnet build Nexus.slnx --no-restore -m:1` 通过，0 警告 0 错误。
- 以 `dotnet test <工程> --no-build -m:1` 执行通用架构 158/158，Framework 的 Domain 4/4、Application.Contracts 22/22、HttpClients 14/14、HttpApi 19/19，原隔离 Sample.IntegrationTests 15/15，均未跳过。
- OpenAPI 及示例由工单 01 的 [check_contract.py](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py) 验证通过。已核对本次文档路径、链接、标题锚点及变更目录。
- 在 e204faf 上对 modules/iam/test/Nexus.Iam.IntegrationTests 加 `--filter 'FullyQualifiedName~MetadataDiscoveryTests|FullyQualifiedName~Manifests.ManifestTests|FullyQualifiedName~IntegrationTests.Architecture'`，30/30 通过，无跳过。包含 21 项发现检查、4 项发布集成和 5 项装配检查。两个启动实例均通过 TestServer 启动。首发外部 JSON 后，.NET 同版本重放仍为 r1。尝试改动目录的普通用户令牌被拒绝，目录未变。
- 同步工单 03 的集成提交 66eeae6 后，重新还原并构建 Nexus.Iam.IntegrationTests，0 警告 0 错误。以 `--filter 'FullyQualifiedName~MetadataDiscoveryTests|FullyQualifiedName~Discovered_and_external_catalogs|FullyQualifiedName~IntegrationTests.Architecture'` 复验 27/27 通过，未跳过。无前端改动，未运行浏览器或全量回归。
