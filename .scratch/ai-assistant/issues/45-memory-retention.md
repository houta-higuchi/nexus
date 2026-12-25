Status: ready-for-agent
Blocked by: 31, 44

# 45: 记忆范围与遗忘

**What to build**

异步候选经确认生效，收窄范围或撤权后旧内容退出召回。

Phase 5 · 规格用户故事 4、19、73、74、75、76 · 验收 T23

**不涉及范围**　自动发布组织规则、用历史授权恢复当前已受限的来源。

## 验收条件

- [x] Integration Test · 异步提取候选保留来源与修订，确认前不注入模型。临时会话、关闭提取或敏感资料不得自动生成可用候选。
- [x] Integration Test · 将范围从 A、B 缩小到仅 A，切换分支并撤销 B 后检查模型请求，B 的记忆、摘要、缓存及派生结论都不可见。
- [x] Unit Test · 按可控时钟区分到期、业务失效与主动删除，冲突偏好遵循当前明确指令，旧版本不能重新进入召回。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `aa4a5d1`，见[实施和验证](../../../docs/ai/assistant/changes/0049-45-memory-retention.md)。在 nodejs 构建 Memory、Assistant、AI API，设置隔离 PostgreSQL 的 `ASSISTANT_TEST_DB` 后执行 `node --test --test-isolation=none modules/memory/core/test/*.test.mjs services/ai-api/test/memory.test.mjs`。在 apps/ai-assistant 执行 `node --test test/library.test.mjs`。

合成场景验证异步候选、确认、开关、敏感和临时会话隔离、时钟、业务失效及删除。捕获模型实际请求，缩小范围和切换分支只保留可用偏好与历史，预热检索后撤销旧版本许可也没有把旧偏好或内容送出。推断偏好采用 30 天有效期，进程内异步任务可能在重启时丢失。真实 IAM、File 与资料分级联调 **BLOCKED**，缺少已接通的身份与版本授权。
