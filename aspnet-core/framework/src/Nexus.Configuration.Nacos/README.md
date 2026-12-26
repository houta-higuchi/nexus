# Nexus.Configuration.Nacos

[模块入口](NexusConfigurationNacosModule.cs)只声明 ABP 模块。宿主直接引用本项目，在根模块的 `[DependsOn]` 中声明 `typeof(NexusConfigurationNacosModule)`，使用 [AddNacosAsync](Extensions/NacosConfigurationExtensions.cs) 在启动时读取一份服务配置。业务代码继续使用 `IConfiguration`、配置节或 Options。

```csharp
using Nexus.Configuration.Nacos.Extensions;

var builder = WebApplication.CreateBuilder(args);
// 如有显式测试配置，先通过 builder.Configuration.AddConfiguration 注入。
await builder.Configuration.AddNacosAsync();
// 此后再消费配置并装配 ABP 模块。
```

## 部署与读取

默认关闭。启用时通过部署环境设置下列变量。由密钥服务单独注入 `Nacos__Username` 和 `Nacos__Password`，只授予目标文档的读取权限。发布使用另一身份。

```sh
export Nacos__Enabled=true
export Nacos__ServerUrl=https://config.example.org/nacos
export Nacos__NamespaceId=staging
export Nacos__Group=NEXUS
export Nacos__DataId=iam-api.json
export Nacos__TimeoutSeconds=10
```

使用 Nacos 3.x [登录接口](https://nacos.io/docs/v3.2/manual/user/auth/)和 [Client OpenAPI](https://nacos.io/docs/v3.2/manual/user/open-api/)。地址包含服务上下文，使用 HTTPS。仅允许回环测试使用 HTTP，登录和读取均绕过代理。HTTPS 沿用系统代理配置。环境按真实 Namespace ID 隔离，同一服务的副本共用稳定的 Group 和 Data ID。文档是 UTF-8 JSON 对象，例如

```json
{"Audit":{"RetentionDays":7}}
```

以嵌套对象表达层级。保留数字和布尔类型，双下划线只用于部署变量。禁止大小写或展开后重复的键和远程 `Nacos` 节。站点引导、Issuer、证书、密钥环、连接串及凭据等由部署端设置。受保护键由 [NacosDocument](Startup/NacosDocument.cs) 逐层检查，匹配时拒绝整个文档。禁止将地址、凭据或配置文档交给浏览器。

按键从高到低依次使用显式测试覆盖、命令行、环境变量、Nacos、本地应用配置文件和消费者默认值。启用时登录与读取共用总超时，默认 10 秒。缺失必填参数、超时、鉴权失败、文档不存在或无效均终止启动。成功后只使用启动快照，发布或回滚后重启生效。

## 验证与回退

参见 [IAM API 示例](../../../services/src/Nexus.Iam.HttpApi.Host/README.md)。在 `aspnet-core/` 下执行 `dotnet test Nexus.slnx --filter FullyQualifiedName~Nacos`。回退前恢复必要的本地配置，将 `Nacos__Enabled` 设为 `false` 并重启，核对生效值和清理结果。
