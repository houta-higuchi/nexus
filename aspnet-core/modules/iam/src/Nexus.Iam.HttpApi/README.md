# Nexus.Iam.HttpApi

## 管理 HTTP 接口

控制器实现 [应用服务契约](../Nexus.Iam.Application.Contracts/README.md)。例如 [UserController](Controllers/UserController.cs) 将 /api/iam/users 下的请求转交 IUserAppService。[AdminFilter](Filters/AdminFilter.cs) 验证 Bearer 会话、权限和工作单元，并转换业务错误。路由与权限表见 [IAM API 宿主](../../../../services/Nexus.Iam.HttpApi.Host/README.md)。

修改控制器后检查 ABP API 描述、原有请求路径和 HTTP 状态码。不要在本层注入应用服务实现类或数据库上下文。

## 装配和验证

模块入口为 [NexusIamHttpApiModule](NexusIamHttpApiModule.cs)。项目作为类库加载。在 `aspnet-core/` 下执行以下命令。涉及真实宿主的集成测试需按[测试说明](../../test/Nexus.Iam.IntegrationTests/README.md)准备环境。

```sh
dotnet build modules/iam/src/Nexus.Iam.HttpApi/Nexus.Iam.HttpApi.csproj
dotnet test Nexus.slnx --filter FullyQualifiedName~ArchitectureTests
```
