# 0032 IAM 应用信息输出映射

## 变更背景

[工单 06](../../../../.scratch/dotnet-structure/issues/06-mapping.md) 基于 `dd271ca`。管理列表、门户重复组装业务应用摘要，登录解析需要独立的只读输出。

## 变更内容与范围

在 IAM Application 接入模块级 Mapperly，按两个 DTO 分别生成从业务应用构造输出的代码。管理列表与门户复用摘要映射，登录解析保留空目标处理。登录失败与挑战继续显式处理。同步项目说明、设计文档、应用单元测试及 ABP 集成测试。

## 影响分析

在集中包管理中声明 Volo.Abp.Mapperly 和 Riok.Mapperly，只有 Application 直接引用。构建检查生成代码与映射诊断，通过 ABP 模块验证映射解析与实际调用。单测对照原有只读字段、空值和失败结果的标识保护，集成测试复核架构与服务行为。无新增跨业务模块依赖。

## 不涉及范围

不引入 AutoMapper，不向聚合映射，不修改 DTO、登录响应、授权、锁定、审计、查询、数据库模型与前端。

## 实施结果

- 基线上首个 ABP 集成用例因缺少 `IAutoObjectMappingProvider<NexusIamApplicationModule>` 失败。注册 AbpMapperlyModule 和模块级提供程序、添加摘要映射后，该用例通过。随后按登录目标和非成功登录分别补充测试，确认各自缺少映射时编译失败，实施后逐项通过。
- Application 直接引用 Volo.Abp.Mapperly 10.7.1 和 Riok.Mapperly 4.3.1。RegistrationAppService 和 AdminAccess 通过构造函数注入的模块映射器复用 ApplicationSummaryMapper，保留原查询、排序及分页。LoginAppService 空目标仍返回 null，其余目标映射为 LoginApplicationDto，显式忽略 Home。
- 两种只读输出都通过构造函数生成，禁止原地更新。登录失败和挑战由手写 LoginResultMapper 构造，保留原来的结果、密码挑战和无标识行为。实施范围与计划一致。

## 验证

- Build Verification 检查 `obj/mapperly-check` 中两份 Mapperly 4.3.1 生成文件。ApplicationSummaryMapper.g.cs 的构造参数依次为 Code、Name、Home、Icon、Enabled，LoginApplicationMapper.g.cs 省略 Home。无 RMG 诊断，解决方案构建 0 警告、0 错误。
- Unit Test 应用层 14 项、领域层 8 项通过。验证原有输出字段、空图标、启用与禁用状态。未知账号、锁定、停用、密码错误、准入拒绝和两种密码挑战都不含用户及会话标识。
- Integration Test 14 项通过。ABP 测试模块解析 `IObjectMapper<NexusIamApplicationModule>` 并执行两种映射。覆盖架构约束、真实宿主、注册、授权和登录保护。共 36 项通过，0 失败、0 跳过。未筛选 EF 专项和浏览器回归，留给工单 10。

在 `aspnet-core/` 下执行以下命令。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
dotnet restore Nexus.slnx
dotnet build modules/iam/src/Nexus.Iam.Application --no-restore --no-incremental -p:EmitCompilerGeneratedFiles=true -p:CompilerGeneratedFilesOutputPath=obj/mapperly-check
find modules/iam/src/Nexus.Iam.Application/obj/mapperly-check -name '*Mapper.g.cs' -exec cat {} \;
dotnet build Nexus.slnx --no-restore
dotnet test Nexus.slnx --no-build --filter 'FullyQualifiedName~MappingTests|FullyQualifiedName~ApplicationContractsTests|FullyQualifiedName~ArchitectureTests|FullyQualifiedName~RegistrationTests|FullyQualifiedName~AuthorizationTests|FullyQualifiedName~ProtectionTests|FullyQualifiedName~LoginPolicyTests' --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false
```
