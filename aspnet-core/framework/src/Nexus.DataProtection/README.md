# Nexus.DataProtection

在 ASP.NET Core 宿主启动时配置 Data Protection。项目直接引用 Microsoft.AspNetCore.App，不依赖 ABP。业务服务继续注入 `IDataProtectionProvider`，自行指定票据用途。

## 接入

在配置加载完成后、构建宿主之前调用一次。应用名由宿主给出，部署升级时保持一致。

```csharp
using Nexus.DataProtection.Configuration;

builder.AddNexusDataProtection("Nexus.AuthServer");
```

[认证中心](../../../services/src/Nexus.AuthServer/Program.cs) 仅将此配置用于 Data Protection，OpenIddict 的签名和加密证书仍单独加载。[网关](../../../gateways/src/Nexus.WebGateway/Program.cs) 核验 Site 后传入 `"Nexus.WebGateway." + site`。同一站点副本保持相同的应用名、目录和证书，认证中心使用独立的受限目录和证书。改名、删除密钥或移除解密证书都可能导致旧票据失效。

## 配置和扩展

沿用部署的根配置键。可在 `Nexus:DataProtection` 节逐项覆盖，例如通过环境变量 `Nexus__DataProtection__KeyDirectory` 指定目录，也可在最后通过注册回调配置 `NexusDataProtectionOptions`。密钥与密码由部署环境提供。配置变化后重启宿主。

| 配置键 | 用途 |
|---|---|
| KeyDirectory | 本服务各实例可读写的密钥目录，保护访问权限并持久保留。 |
| KeyCertificate | 用于保护密钥环的 PFX 文件路径，证书需带 RSA 私钥。 |
| KeyCertificatePassword | 从受限配置注入的 PFX 密码。 |

除 Testing 外各环境均需提供以上三项。缺失配置、证书不可加载或密码错误时启动失败，检查异常给出的配置键。目录共享与访问权限仍由部署方负责。其他生命周期与算法设置沿用 ASP.NET Core 默认值。

## 测试

仅在 Testing 环境使用内存密钥，不读取 PFX 或写入密钥目录。默认每个宿主独立。测试相同应用的多个副本时，将同一 `EphemeralDataProtectionProvider` 实例注册到这些宿主的服务集合。不同应用名仍隔离。

在 aspnet-core 下执行 `dotnet test framework/test/Nexus.DataProtection.Tests -m:1`。真实宿主旧票据验证命令见[测试项目](../../test/Nexus.DataProtection.Tests/README.md)。
