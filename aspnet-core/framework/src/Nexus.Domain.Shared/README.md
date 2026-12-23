# Nexus.Domain.Shared

[ErrorMessages&lt;TModule&gt;](Localization/ErrorMessages.cs) 通过 .NET ResourceManager 读取一个模块的嵌入式错误资源。纯 .NET 库，无需 ABP 模块入口、HTTP、EF Core 或外部配置。

## 接入

模块 Domain.Shared 引用本项目，按职责在 Errors 下声明公开常量，类型以 ErrorCodes 结尾。通用码形如 `Nexus:Limit`，模块码形如 `Nexus.Iam:ProtectedRole`。在 Localization 下维护默认 .resx，键为完整错误码。按资源所属程序集的模块类型注册单例，消费方通过构造函数注入同一泛型类型。

```csharp
context.Services.AddSingleton(new ErrorMessages<NexusIamDomainSharedModule>("Localization.AdminMessages"));
```

资源路径相对于程序集名。调用 `messages.Get(RoleErrorCodes.ProtectedRole)` 返回“系统管理员授权受保护”。语言按 CurrentUICulture、父文化和默认资源逐级查找。按需增加同名的文化资源，如 AdminMessages.en.resx。

## 使用边界

参数遵循 .NET 复合格式。例如模板 `{0} 最多允许 {1} 项` 配合 `messages.Get("Nexus:Limit", "清单", 12)`。键不存在、文案为空白或参数无法按模板格式化时返回错误码。资源路径配置错误会触发 .NET 资源加载异常。只有明确允许对外展示的数据可作为参数。协议入口负责选择 HTTP 状态和是否返回正文。参考 [IAM 注册](../../../modules/iam/src/Nexus.Iam.Domain.Shared/NexusIamDomainSharedModule.cs) 和 [管理过滤器](../../../modules/iam/src/Nexus.Iam.HttpApi/Filters/AdminFilter.cs)。

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.Domain.Tests` 验证资源行为，执行 `dotnet test test/Nexus.Architecture.Tests` 检查错误码声明。领域类型选用见[约定示例](../../test/Nexus.Domain.Tests/README.md)。
