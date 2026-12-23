# Nexus.Application.Tests

使用独立的标签目录验证 [Nexus.Application](../../src/Nexus.Application/README.md)。测试模块加载通用应用模块、Autofac 测试基座与 PostgreSQL 适配。示例不依赖 IAM，也不发布 HTTP 路由。

在 aspnet-core 下执行以下命令。完整执行按[容器说明](../Nexus.Integration.TestBase/README.md)准备 Docker。

```sh
dotnet test framework/test/Nexus.Application.Tests --filter 'FullyQualifiedName!~Domain_writes'
dotnet test framework/test/Nexus.Application.Tests
```

- [分页](Queries/PageTests.cs)使用 ABP 异步执行器的内存回退验证同名翻页、空页、计数和非法排序。
- [映射](Labels/MappingTests.cs)检查生成的输出和已有对象的写入保护。
- [服务调用](Labels/LabelServiceTests.cs)通过 ABP 代理验证五个操作的授权、排序与写入参数校验和只读边界。Domain_writes 用例启动独立 PostgreSQL，验证工作单元、数据库端投影和分页、模块映射、可见范围与持久化写入。测试通过 EF 的 CommandExecuted 观察实际 SQL。
