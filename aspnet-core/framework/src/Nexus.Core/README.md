# Nexus.Core

纯 .NET 库，仅依赖目标框架。通过项目引用接入，无需 ABP 模块、Web、EF、容器或配置项。

## 浏览器识别

[BrowserInfo](Browsers/BrowserInfo.cs) 接受可空 User-Agent 文本，按 Edg、Firefox、Chrome、Safari 的顺序匹配带斜杠的标记，忽略大小写。Edg 对应 Edge。空值和无法识别的标记返回 null。

```csharp
using Nexus.Core.Browsers;

var name = BrowserInfo.BrowserName("Chrome/120 Safari/537.36 Edg/120"); // Edge
```

仅供展示。调用方负责获取字符串、识别平台并选择回退文案，不能以此作为身份或授权依据。新增浏览器时检查混合标记的优先级并补充[单元测试](../../test/Nexus.Core.Tests/README.md)。

从 aspnet-core 执行 `dotnet test framework/test/Nexus.Core.Tests`。依赖边界用 `dotnet test test/Nexus.Architecture.Tests` 验证。时钟与 ID 使用平台现有类型，在 [IAM 领域模块](../../../modules/iam/src/Nexus.Iam.Domain/README.md) 中装配。
