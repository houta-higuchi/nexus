# Nexus.HttpClients

通过 IHttpClientFactory 创建命名客户端，使用 .NET 共享框架提供的连接池和处理器生命周期。宿主直接注册，无额外 ABP 模块。

## 接入

```csharp
using Nexus.HttpClients.Configuration;

builder.Services.AddNexusHttpClient("logout", TimeSpan.FromSeconds(4), "http.logout", bufferResponse: true);
```

服务构造函数注入 `IHttpClientFactory`，按需 `CreateClient("logout")` 并释放客户端。注册返回 `IHttpClientBuilder`，可接入强类型客户端或在测试中替换远端处理器。

[认证中心](../../../services/src/Nexus.AuthServer/README.md) 在撤销事务完成后发送已签名的登出表单，默认超时 4 秒。[IAM API](../../../services/src/Nexus.Iam.HttpApi.Host/README.md) 会话校验客户端 Issuer 默认超时 10 秒。配置键为 `Nexus:HttpClients:<名称>:Timeout`，例如环境变量 `Nexus__HttpClients__Issuer__Timeout=00:00:07`。启动时校验时长必须大于零且不超过 2147483647 毫秒。代码可在注册之后调用 `services.Configure<NexusHttpClientOptions>("Issuer", o => o.Timeout = TimeSpan.FromSeconds(7))`。

## 受信目标

客户端不读取入站 HTTP 头。默认移除 Cookie、Proxy-Authorization、Authorization 和外部关联值。自定义头及请求正文由调用者构造，不应把 API 密钥等凭据放入通用默认头，也不要把入站请求整体复制到出站消息。命名客户端不自动跳转，不保存 Cookie，不重试 POST。扩展重试处理器时仅显式允许可安全重放的幂等调用。

为指定名称配置 `options.TrustOrigin(issuer, () => correlations.Get())` 后，只有目标和受信地址均为 HTTPS，主机、端口匹配，无用户信息且没有冲突 Host 头时才保留调用者显式添加的 Authorization。关联 ID 按每次发送从服务器上下文读取，仅接受 32 位非空 GUID。读取器应使用单例上下文访问器，避免在配置和长生命周期处理器中捕获请求或作用域服务。

代理也可单独调用 `Nexus.HttpClients.Correlation.TrustedCorrelation.Write(request, trustedOrigin, correlationId)`，传入转发目标、独立配置的受信源和服务端关联值。方法会先清除已有同名头，返回值表示是否成功写入。不从请求头推断可信来源。下游仍需验证调用服务身份，无法验证时重新生成。

默认工厂日志可能携带完整请求路径。组件改用 `Nexus.HttpClients.<名称>` 分类记录请求方法，省略 URL、正文、头和异常数据。业务失败由调用方按协议处理，认证中心继续只记录带客户端标识的警告。

## 测试

在 aspnet-core 下运行 `dotnet test framework/test/Nexus.HttpClients.Tests -m:1`。业务回归入口见[测试说明](../../test/Nexus.HttpClients.Tests/README.md)。

## HTTP 追踪

[HttpTraceHandler](Requests/HttpTraceHandler.cs) 为命名客户端、网关代理和 OIDC 后通道建立独立客户端操作，记录固定名称、方法和响应状态，连接异常保留失败状态。发送前清除追踪头和 Baggage，只有符合上文 HTTPS 受信源规则的请求才附带内部 `traceparent`。默认传输关闭自动追踪头注入及重定向。替换传输时也应保持这些限制。

[ClientCertificateTransport](Requests/ClientCertificateTransport.cs) 将证书连接池和普通连接池隔离。宿主传入可信源、路径判定、证书路径和密码，只有同源 HTTPS 且符合宿主条件时使用证书。网关与 IAM API 仅为内部会话端点使用证书。配置步骤见[跨服务追踪](../../../gateways/src/Nexus.WebGateway/README.md#跨服务追踪)。

## 全量 HTTP 出站指标

Web 宿主启用指标后，同步与异步发送按一次调用记录一次请求和一次耗时，覆盖命名客户端、后通道及代理。出站失败独立于入口结果，登出回调失败不会重写登录服务的响应。详见 [HTTP 性能指标](../Nexus.AspNetCore/README.md#http-性能指标)。

操作名默认 `http.client`，其他操作由宿主指定。IAM 会话和登出客户端选择 `bufferResponse: true`，由追踪处理器使用原配置时长限制发送和完整响应缓冲。外层 `HttpClient.Timeout` 设为无限，避免外层先取消。到期抛出的 `TaskCanceledException` 包含 `TimeoutException`，指标记为 `timeout`。调用方取消单列为 `cancelled`。网关 OIDC 后通道同样使用独立期限，缓冲上限 10 MiB。

需要流式读取时保留默认 `bufferResponse: false`。此时保留原客户端超时及按响应头返回行为。代理转发同样不提前读取响应体。若外层只传来取消信号，处理器无法区分其来源，记为 `cancelled`。

## 权限清单发布

[ManifestPublisher.PublishAsync](Authorization/ManifestPublisher.cs) 接受专用 HTTPS 客户端、应用、模块、独立发布凭据和 JSON 清单，成功返回应用 revision 与模块版本。专用客户端使用受信 IAM 配置指定 BaseAddress，按上文为同一源配置 TrustOrigin，关闭重定向。凭据按单次请求传入，禁止复制登录用户的 Authorization。失败保留 HTTP 错误状态，调用方不得自动换用新基线重试。开发启动与部署发布共用[登记协议](../../../../docs/iam/authorization/registration.md)。

## 机器身份

专用机密客户端、目标受众、角色适用主体及服务端接入见[机器身份独立调用](../../../../docs/iam/authorization/machine-identities.md)。

[OperationRoutes.MatchAsync](Authorization/OperationRoutes.cs) 按实际 HTTP 请求与可信 apis 目录识别唯一入口，校验转发操作头。返回 200 后取 Api 中的 code、operation，按对应主体和版本独立鉴权。兼容路由及判别值限制见[API 准入](../../../../docs/iam/authorization/api-permission.md#兼容入口的选择器)。

## 工厂上报

目标服务使用 [MachineAuthorization.AuthorizeReportAsync](Authorization/MachineAuthorization.cs) 复核设备登记工厂、请求归属与本次机器授权。提供受信设备台账的异步查询，设备缺失或停用时返回 null。仅状态码 200 允许写入，依赖异常时中止。详见[机器接入](../../../../docs/iam/authorization/machine-identities.md)。
