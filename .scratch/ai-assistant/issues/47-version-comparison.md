Status: ready-for-agent
Blocked by: 46

# 47: AI 版本对照评测

**What to build**

相同预算比较质量、延迟与成本，验证独立替换适配器。

Phase 5 · 规格用户故事 61、62、78、79 · 验收 T25

**不涉及范围**　预设未经实验的质量阈值、自动切换生产部署与完整服务拆迁。

## 验收条件

- [x] Integration Test · 固定样本、权限与预算重复比较两个配置，输出完成率、召回、引用正确与覆盖率、首段和总耗时分位数、Token 及单次成功成本。
- [x] Integration Test · 保留各项基线、阈值来源、失败样本和版本修订，明确未知费用和缺失指标，阈值未确定时不宣称达标。
- [x] Build Verification · 只装配选定模块构建最小宿主，替换公开契约下的适配器后独立构建成功，未引用另一模块内部实现。
- [x] Integration Test · 在替换前后重跑同一组公开用例，核对授权范围、取消、故障行为与返回契约保持一致。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `6ad8b4b`，同步集成到 `baf72f8`。按 [Node.js 复现步骤](../../../nodejs/README.md)执行 `node --test --test-isolation=none modules/evaluation/core/test/*.test.mjs services/ai-api/test/feedback.test.mjs` 和 `pnpm --filter @nexus/model-probe test`。同一核验条款的两份预算修订各复跑两轮，每档四次均召回，预算不足的两次均未完成。保留检查记录、差值、未知计量与阈值待评审状态。独立编译直调与回环 HTTP 入口，复验授权、撤权、取消、故障与返回。

[实施记录与实测基线](../../../docs/ai/assistant/changes/0051-47-version-comparison.md)只覆盖受控合成环境，范围内无阻塞。未评估真实模型、企业授权或生产费用。
