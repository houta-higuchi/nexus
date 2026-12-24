Status: ready-for-agent
Blocked by: 02

# 04 跨服务分布式追踪

## 交付内容

通过现有网关关联测试发起登录后请求，在隔离接收端区分代理转发、网关及 IAM API 各自的会话校验，保留原有审计关联和授权语义。

[规格](../spec.md)用户故事 2、4、5、7、8、15、18、27、45。对应[验收标准](../../../docs/framework/observability/acceptance.md) A03、A06。

## 验收条件

- [ ] Integration Test　成功与拒绝请求均能追踪实际经过的服务，YARP、OIDC Backchannel 和命名客户端的父子 Span 正确，无重复服务端操作。IAM 和 File 站点使用不同服务名。
- [ ] Integration Test　在浏览器入口和未受信直连入口伪造追踪标识、采样位及 Baggage。服务重新建链，只有经核验的内部请求可继承，未获准的第三方收不到内部上下文。
- [ ] Integration Test　认证中心区分浏览器流量和内部会话校验。响应仅含一个关联 ID，复用审计 ID 仍要求双向 TLS、证书指纹及有效单值。403 审计按原权限可查。
- [ ] Integration Test　后通道登出失败时入口仍可返回 204，出站失败单独可见，票据、令牌和查询参数不进入遥测。

## Comments
