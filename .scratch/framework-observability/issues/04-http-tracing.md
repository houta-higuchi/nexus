Status: ready-for-agent
Blocked by: 02

# 04 跨服务分布式追踪

## 交付内容

通过现有网关关联测试发起登录后请求，在隔离接收端区分代理转发、网关及 IAM API 各自的会话校验，保留原有审计关联和授权语义。

[规格](../spec.md)用户故事 2、4、5、7、8、15、18、27、45。对应[验收标准](../../../docs/framework/observability/acceptance.md) A03、A06。

## 验收条件

- [x] Integration Test　成功与拒绝请求均能追踪实际经过的服务，YARP、OIDC Backchannel 和命名客户端的父子 Span 正确，无重复服务端操作。IAM 和 File 站点使用不同服务名。
- [x] Integration Test　在浏览器入口和未受信直连入口伪造追踪标识、采样位及 Baggage。服务重新建链，只有经核验的内部请求可继承，未获准的第三方收不到内部上下文。
- [x] Integration Test　认证中心区分浏览器流量和内部会话校验。响应仅含一个关联 ID，复用审计 ID 仍要求双向 TLS、证书指纹及有效单值。403 审计按原权限可查。
- [x] Integration Test　后通道登出失败时入口仍可返回 204，出站失败单独可见，票据、令牌和查询参数不进入遥测。

## Comments

### 2026-12-24 · HTTP 追踪与服务身份

- 按[实施记录](../../../docs/framework/observability/changes/0004-implementation.md)在现有 Web 管道和客户端边界建立 HTTP Span。部署按站点[分别配置服务名、证书与信任指纹](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md#跨服务追踪)。不改变审计关联、认证和授权逻辑。
- 真实登录覆盖成功与拒绝，各核对 7 个 HTTP Span。网关到 IAM API 使用 Kestrel 双向 TLS。认证中心使用 TestServer 模拟已通过 TLS 校验的客户端证书。在 OIDC 授权码兑换也提供客户端证书时回调返回 400，因此只在受信任 Issuer 的会话端点使用独立的证书连接，浏览器与授权码兑换保持原协议。
- 使用 .NET SDK 10.0.107、真实 PostgreSQL 与 Redis 容器、进程内 OTLP 接收端。验证入口见 [IAM 追踪测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#http-追踪)。本单验证应用出站数据，SigNoz 平台回查由工单 13 覆盖。
- 验证通过。构建受影响的宿主和测试工程，运行 `Nexus.Iam.IntegrationTests` 上述 4 项、`Nexus.AspNetCore.Tests` 14 项、`Nexus.HttpClients.Tests` 13 项、`Nexus.Architecture.Tests` 149 项，均无失败和跳过。后通道回调 503 记录为独立失败，入口仍为 204。真实回环接收端未收到第三方追踪头。相对链接和 `git diff --check` 检查通过。
