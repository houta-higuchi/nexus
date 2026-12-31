Status: ready-for-agent
Blocked by: 26

# 27: 向量索引换代

**What to build**

更换向量模型后追平、切换和回退，旧引用仍可核验。

Phase 2 · 规格用户故事 15、45 · 验收 T14、T15

**不涉及范围**　修改原始文件版本或以相同维度推断模型兼容。

## 验收条件

- [x] Integration Test · 使用两个维度相同但语义空间不同的模型，切换前后分别捕获查询向量目标，同一查询不混用索引空间。
- [x] Integration Test · 后台重建时新增文件版本并撤权，追平增量且验证成功后才切换。故障时旧代过期不能直接回切。
- [x] Integration Test · 完成切换和安全回退后，已授权的历史引用仍按原文件版本及位置打开，新索引不可恢复已撤权内容。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `cfd4414`。按[运行说明](../../../nodejs/README.md)在 nodejs 构建 Knowledge、AI API 后执行 `node --test services/ai-api/test/retrieval.test.mjs`。在隔离 PostgreSQL 16.14 + pgvector 0.8.2 和 PGlite 各通过 8 项，含 4 项换代测试。核对同维模型出站、并发切换、追平与验证失败、旧代过期、撤权以及原文件 v2 第 2 行的引用。仅用合成数据。真实 IAM 与 File 联调仍为 BLOCKED。详见[变更记录](../../../docs/ai/assistant/changes/0031-27-index-rotation.md)。
