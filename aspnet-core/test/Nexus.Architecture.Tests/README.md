# Nexus.Architecture.Tests

在 aspnet-core 下运行 `dotnet test test/Nexus.Architecture.Tests`。只需 .NET SDK 与工作树源码。测试通过项目通配引用构建和检查生产程序集，无需启动应用、数据库或容器。

[解决方案检查](Solution/ArchitectureTests.cs) 自动发现业务、框架、网关、宿主及测试工程，比较源码、项目引用和模块装配。[原有正反例](Rules/StructureRuleTests.cs)、[依赖方向](Rules/DependencyRuleTests.cs) 和[发布边界](Rules/PublicationRuleTests.cs) 可按测试类名筛选。新增职责时同步补齐正反例和[依赖说明](../../docs/framework/dependency-graph.md)。

静态检查覆盖显式服务声明与控制器接口，约定发布须由具体实现直接声明。[错误码规则](Rules/ErrorCodeRuleTests.cs) 检查生产程序集公开的 *ErrorCodes 常量是否符合命名要求且全局唯一。实际路由、权限和响应由消费方在运行时验证，见[约定发布](../../framework/test/Nexus.HttpApi.Tests/README.md)和 [IAM 专项](../../modules/iam/test/Nexus.Iam.IntegrationTests/Architecture/ArchitectureTests.cs)。规则范围和例外见[测试说明](../../docs/testing.md)。

[受控查询反例](Rules/ProtectedQueryRuleTests.cs) 与解决方案源码检查共用 [Roslyn 规则](Rules/SourceRules.cs)。模块的 Domain、Application、HttpApi 及其共享和契约项目禁止直接使用原生 SQL、存储过程、独立驱动、忽略过滤器与绕过跟踪的批量命令。隔离商品示例和宿主在同一测试工程中，商品仓储也执行这些检查，并检查直接查找跟踪实体和跨模块内部访问。可在 aspnet-core 下执行 `dotnet test test/Nexus.Architecture.Tests -m:1 --filter 'FullyQualifiedName~ProtectedQueryRuleTests|FullyQualifiedName~Solution.ArchitectureTests'`。

隔离商品完整性检查交给已授权的写入和数据库约束。示例代码不得注入 DbSet，或为订单打开查询。对下单客户的 Set 调用仅允许直接传入行授权 Filter 或 Original，允许先加 AsNoTracking。其他独立查询源限已有的商品、商品明细与项目成员。反例覆盖直接按客户编码探测、订单投影、提前筛选、绕过仓储注入和未登记类型别名。

检查按可见的 C# 标识符和命名空间识别风险。生产持久化适配器、动态调用及运行时数据范围还需依赖边界检查和专项集成验证。
