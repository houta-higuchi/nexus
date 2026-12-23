Status: ready-for-agent
Blocked by: 03, 04

# 11 统一出站 HTTP 客户端

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q11、54、61 · [前置 03](03-test-base.md) · [前置 04](04-core.md)

## Nexus.HttpClient

**现有入口**　IAM Host/Program.cs，AuthServer/Authentication/LoginEndpoints.cs、Logout/BackchannelLogout.cs。

复用 IHttpClientFactory 管理命名或强类型客户端、超时、禁用跳转和 Cookie、脱敏及可信传播入口。保留 Issuer 和 logout 配置及提交后发送顺序。

**验收示例**　Issuer 10 秒，logout 4 秒，失败的通知只记录警告。

## 技术约束与不涉及范围

只向明确受信的目标传递允许的请求上下文。

**不涉及范围**　默认重试写请求、自动转发凭证、改成可靠消息。

## 验收条件

- [ ] Unit Test 伪处理器确认配置覆盖、取消、敏感头隔离及无重复 POST。
- [ ] Integration Test 真实会话验证与登出通知兼容，远端失败不撤销已提交结果。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
