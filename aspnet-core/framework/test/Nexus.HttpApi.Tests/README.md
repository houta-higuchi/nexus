# Nexus.HttpApi.Tests

在 aspnet-core 执行 `dotnet test framework/test/Nexus.HttpApi.Tests`。使用 [TestEnvironment](../Nexus.Integration.TestBase/README.md)、[普通启动器](../../src/Nexus.AspNetCore/README.md) 和 TestServer，无需数据库或 Docker。

[测试模块](NexusHttpApiTestsModule.cs) 选择本程序集的标准服务，注册测试认证方案和重复业务码。认证头仅在此测试中构造示例身份。[发布测试](Publication/PublicationTests.cs) 将 API 描述与实际端点逐条对照。Topic 通过继承提供两个读操作，额外的公开删除方法不会发布。Draft 只继承远程标记，Orphan 未声明具名应用服务契约，两者均不发布。

Note 验证五条 CRUD 路由、请求体、主键和空删除响应。不同 ID 触发业务冲突、验证、权限、资源缺失、并发、依赖故障与未知异常。这里不验证持久化，数据库行为见[应用服务测试](../Nexus.Application.Tests/README.md)。IAM 的显式控制器、权限和 409/412 差异由 [IAM 集成测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/README.md) 覆盖。

[应用服务追踪测试](Tracing/ApplicationTracingTests.cs)通过回环 OTLP 接收端核对约定 HTTP 路由和本地 DI 调用。创建 Note 时嵌套调用 Topic，在异步读取时发出手动步骤 `catalog.read`，数量 4 触发测试异常。双宿主分别开启和关闭自动拦截，检查服务 Span、手动步骤及授权拒绝分类。

[请求日志测试](Tracing/RequestLogTests.cs) 从真实响应关联 ID 反查回环接收端的入口摘要与服务端 Span。普通端点和 MVC 异常使用同一查询方式。用敏感标记检查原始 OTLP 报文，并验证取消、拒绝与技术故障的区别。
