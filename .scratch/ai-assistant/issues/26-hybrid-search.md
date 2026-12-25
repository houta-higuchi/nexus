Status: ready-for-agent
Blocked by: 19, 24

# 26: 混合检索

**What to build**

编号与中文语义联合查证，重排不可用时安全降级。

Phase 2 · 规格用户故事 5、9、44 · 验收 T14

**不涉及范围**　更换独立搜索引擎、向量模型换代和全量统计。

## 验收条件

- [x] Integration Test · 以固定 R2 样本比较精确编号、中文词法、向量和 RRF 融合，按有权来源统计召回率、精确率与首个正确排名。
- [x] Integration Test · 输入同义词、代词和相近编号，核对改写保留原问题及型号，父节或邻块补全不带入无关或无权资料。
- [x] Integration Test · 让无权文档相似度最高，实际重排和模型请求均无其内容。重排不可用时仅返回仍获准的融合结果并标出降级。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `7250f8b`。按[复验说明](../../../nodejs/README.md)在 nodejs 构建 Knowledge 和 AI API 后执行 `node --test services/ai-api/test/retrieval.test.mjs`。PGlite 和独立 PostgreSQL 16.14 + pgvector 0.8.2 均通过 4 项 Integration Test。R2 融合 Recall@2 为 7/7，Precision@2 为 7/9，7 题首个正确排名均为 1。已核对授权过滤、改写、邻行、重排故障、实际模型请求及助手引用。仅限隔离合成样本。真实 IAM 和 File 逐版本授权仍为 BLOCKED，索引换代见工单 27。详见[变更记录](../../../docs/ai/assistant/changes/0030-26-hybrid-retrieval.md)。
