Status: ready-for-agent
Blocked by: 03, 04

# 05 领域约定、错误与本地化

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q38–39、42–48 · [前置 03](03-test-base.md) · [前置 04](04-core.md)

## Nexus.Domain.Shared 与 Nexus.Domain

**现有入口**　Domain.Shared/Errors、Localization/AdminMessages.resx，BusinessApplication，UnifiedSession，AdministrationResult。

统一错误命名、资源注册与回退，检查重复。将实体能力按实际需要接入，保留业务结果、相等性和同步撤权。若现有实体无法无损接入则保留专用实现，在示例验证标准路径。

**验收示例**　角色保护仍映射到已发布的角色错误码。

## 技术约束与不涉及范围

领域层不能依赖 HTTP，错误状态交给协议入口处理。

**不涉及范围**　通用 Result 强制替换、改变聚合语义、引入分布式消息。

## 验收条件

- [ ] Unit Test 验证同 Code 不同字段的比较、会话新旧实例、资源缺失及错误参数。
- [ ] Integration Test 复核已发布错误码、角色拒绝和迁移快照，Static Analysis 检查错误码冲突。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
