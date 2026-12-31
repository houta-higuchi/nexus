Status: ready-for-agent
Blocked by: 12

# 44: 个人长期记忆

**What to build**

显式保存偏好，按助手召回，允许纠错、关闭、删除。

Phase 5 · 规格用户故事 73、74、75 · 验收 T23

**不涉及范围**　自动从会话推断偏好或让记忆替代企业证据。

## 验收条件

- [x] Integration Test · 用户明确保存个人偏好，后续会话在指定助手中可用。换用户、换未绑定助手或进入临时会话时不注入，临时会话也不写入。
- [x] Unit Test · 当前明确指令优先于旧偏好，记忆不能提升权限。更正后仅最新有效值可被召回。
- [x] Integration Test · 用户能查看来源、更正、删除、清空或关闭记忆，随后捕获实际模型请求，确认已移除内容不会通过索引和缓存返回。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `705ea34`。在 `nodejs/` 构建 Memory、Assistant 与 AI API，设置隔离 PostgreSQL 16 的 `ASSISTANT_TEST_DB`，执行 `node --test --test-isolation=none modules/memory/core/test/*.test.mjs services/ai-api/test/memory.test.mjs`。通过公开设置入口和实际出站请求验证显式偏好、助手与用户隔离、临时会话、当前指令、纠错、关闭与遗忘。数据库重启、并发修订与跨实例清空验证通过。

在 `apps/ai-assistant/` 执行 `node --test test/library.test.mjs`，Chrome 验证来源、更正、关闭、删除和清空。合成模型仅演示固定回答，默认回环演示仅进程内保存偏好，可显式启用 PostgreSQL。真实 IAM 联调 **BLOCKED**，缺少站点注册与凭据。候选与来源撤权见工单 45。详见[实施记录](../../../docs/ai/assistant/changes/0048-44-personal-memory.md)。
