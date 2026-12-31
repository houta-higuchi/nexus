Status: ready-for-agent
Blocked by: 25, 26

# 28: 多来源比较与冲突处理

**What to build**

版本冲突并列显示，设备记录和手册各有依据。

Phase 2 · 规格用户故事 8、11、12、13、56 · 验收 T14、T15

**不涉及范围**　生产设备数据采集、自动裁定未确认标准和完整统计。

## 验收条件

- [x] Integration Test · 比较两版手册，分别展示适用范围、差异和可打开的版本定位。权威性无法判定时并列说明。
- [x] Integration Test · 同一故障提问同时使用合成上报数据与文件手册，测量记录和手册条款分别可核验，推断标明限制。
- [x] Unit Test · 对同一陈述关联多条依据，去重重复来源，拒绝无效标识。移除关键依据后不得保留原确定性结论。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `b6c78c1`，同步到 `c05d68e`。在 nodejs 构建受影响包后执行 `node --test --test-isolation=none modules/assistant/core/test/evidence.test.mjs services/ai-api/test/comparison.test.mjs`，在 apps/ai-assistant 执行 `node --test test/comparison.test.mjs`。已通过多依据、版本冲突、设备与手册联合核验、撤权及手机宽度 Chrome 刷新与阅读器测试。见[复现步骤](../../../apps/ai-assistant/README.md)和[变更记录](../../../docs/ai/assistant/changes/0032-28-source-comparison.md)。仅使用合成 E001、固定时段和两版条款。真实 IAM 与 File 联调仍为 BLOCKED。
