Status: ready-for-agent
Blocked by: 03, 04

# 15 统一 Data Protection 装配

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q58、61 · [前置 03](03-test-base.md) · [前置 04](04-core.md)

## Nexus.DataProtection

**现有入口**　AuthServer/Program.cs、WebGateway/Program.cs、TestKeyProvider。

提取配置绑定、应用名称、证书及持久化加载，保留测试环境临时提供程序和各站点隔离。启动失败诊断不得含密码。

**验收示例**　同站点共享配置可跨实例读取，另一站点拒绝。

## 技术约束与不涉及范围

应用名与密钥共享边界由宿主确定，保持每个站点隔离。

**不涉及范围**　调整 OIDC 签名或加密证书、合并站点隔离域。

## 验收条件

- [ ] Unit Test 配置缺失、错误证书和测试替换路径可验证，日志不含敏感配置。
- [ ] Integration Test 旧票据在相同配置下可读，跨站点和跨应用不可读，测试密钥不污染生产目录。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
