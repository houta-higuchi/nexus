Status: ready-for-agent
Blocked by: 02

# 03 提取通用测试装配和容器

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q66 · [前置 02](02-architecture.md)

## Nexus.TestBase 及按需拆分的测试支持库

**现有入口**　Nexus.Iam.TestBase/Fixtures/ModuleFixture.cs，AdminFixture、BrowserFixture、GatewayTests。

复用泛型模块启动、配置替换、作用域和 finally 关闭。按使用方隔离 PostgreSQL、Redis 容器及宿主辅助，接入至少一个 IAM 模块测试和一个真实宿主测试。保留独立测试时钟替换入口。

**验收示例**　ModuleFixture.RunAsync<TModule> 在回调失败后仍释放资源。

## 技术约束与不涉及范围

按测试实例隔离外部资源，销毁顺序与创建顺序相反。

**不涉及范围**　共享业务测试数据、让纯单元测试依赖 Docker。

## 验收条件

- [ ] Unit Test 覆盖异常和取消后的清理及配置隔离。
- [ ] Integration Test 两次隔离运行不串数据库或 Redis 数据，IAM 登录夹具仍按原业务流程启动。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
