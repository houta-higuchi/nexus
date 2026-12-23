Status: ready-for-agent
Blocked by: 01

# 02 独立通用架构检查

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q62–65、67、72 · [前置 01](01-baseline.md)

## test/Nexus.Architecture.Tests

**现有入口**　IAM IntegrationTests/Architecture/ArchitectureTests.cs，Nexus.slnx，docs/coding-conventions.md。

提取通用规则到 test/Nexus.Architecture.Tests。自动发现业务层和纯技术项目，按允许方向和实际需加载的模块核对引用。保留 IAM API 描述测试，同步调整旧的逐项注册、LINQ 和显式控制器规范，保留手写代码规范。

**验收示例**　纯 Core 无 Module 通过，Framework 引用 IAM 失败。

## 技术约束与不涉及范围

按项目性质建立规则，保留对未授权引用的失败断言。

**不涉及范围**　新增 Analyzer、放松现有业务隔离约束。

## 验收条件

- [ ] Static Analysis 检出反向引用、跨模块实体、Application 引入 EF、契约泄露实体、服务定位器及重复发布。
- [ ] Unit Test 正反例覆盖纯库、缺失 DependsOn、显式和约定式 API 的区别，现有 IAM 规则可追溯。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
