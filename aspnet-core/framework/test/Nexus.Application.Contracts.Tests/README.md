# Nexus.Application.Contracts.Tests

[公开契约测试](Pagination/PageInputTests.cs) 验证 [PageInput 和分页结果](../../src/Nexus.Application.Contracts/README.md) 的 JSON 字段、缺省值、页大小上限、临界乘积与偏移量。具名查询示例通过受保护的白名单仅允许 Name 和 Name desc。直接调用与 Data Annotations 入口均拒绝非法输入。

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.Application.Contracts.Tests`。无需宿主或数据库。旧协议兼容性另见 [IAM 分页集成测试](../../../modules/iam/test/Nexus.Iam.IntegrationTests/Pagination/PaginationTests.cs)。

[操作权限](Authorization/OperationPermissionTests.cs) 验证接口方法与显式实现的权限发现、联合权限、大小写、缺失声明和拒绝事件名。
