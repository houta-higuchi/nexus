Status: ready-for-agent
Blocked by: 20, 24

# 25: 知识来源同步

**What to build**

乱序漏发后对账，最新版本等待就绪，删除还原生效。

Phase 2 · 规格用户故事 25、35、36 · 验收 T12

**外部前置条件**　File 须提供含来源修订的可靠增量通知以及可对账的权威状态。不能根据单次分页推断所有成员。 缺失时将相应联调记为 BLOCKED。

**不涉及范围**　更改 File 内部存储、直接读表或创建全量统计清单。

## 验收条件

- [x] Integration Test · 对版本新增、改名、标签、目录子树变化注入重复和乱序通知，按权威状态收敛，旧修订不能覆盖新结果。
- [x] Integration Test · 模拟漏发删除通知，定期对账后停止检索已删除文件，还原后按最新规则和权限重新判定成员。
- [x] Integration Test · V2 准备中询问最新只能等待，不能用 V1 代答。显式指定 V1 时仍按原授权和版本读取，交付前再复核最新语义。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 c5343c8，复验前快进到 d195ef8。以上勾选仅指隔离合成范围。[复验步骤和结果](../../../docs/ai/assistant/changes/0029-25-source-sync.md)。

- 设置 ASSISTANT_TEST_DB 指向临时 PostgreSQL 16，在 nodejs 构建后执行 `node --test --test-isolation=none modules/knowledge/core/test/source-sync.test.mjs services/ai-api/test/latest.test.mjs`。四项来源和两项助手集成测试均通过。旧修订、跨租户、单页及滞后读取没有覆盖新状态。漏发删除由周期对账补偿，还原后仍复核现行规则和权限。
- 通过 knowledgeBases 的 latestFileId 显式查最新版本。固定 V1 读取 60℃，V2 准备中无额外模型出站，就绪后引用定位 75℃。交付鉴权期间出现 V3 时拒绝交付 V2。受影响三包构建、类型、依赖及 93 项回归通过。
- 真实 T10 与 File 增量和对账联调仍为 **BLOCKED**。缺少 IAM 委派、File 逐版本授权、可靠来源修订通知和权威对账契约。默认站点未开启，仅验证受控 API。

2026-12-27 · [增量消费](../../../docs/ai/assistant/changes/0077-source-events.md)和[完整对账](../../../docs/ai/assistant/changes/0080-source-reconciliation.md)在单租户隔离环境接通真实 File、IAM、RabbitMQ 与 Node，核对重复、乱序、漏删、恢复、换版和失权。逐类变更与规则和权限同时调整另见[合成用例](../../../nodejs/modules/knowledge/core/test/source-sync.test.mjs)。[另询最新](../../../docs/ai/assistant/changes/0084-latest.md)在独立 FileQa 核对固定 V3、等待 V4 和 V5 发布后拒绝陈旧结果。未将两条链路串为企业知识库检索，保留原勾选。
