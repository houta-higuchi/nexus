# 0030 工单 26 混合检索

## 变更背景

基线 `7250f8b` 已含 19 的按行证据与 24 的获准成员。[工单 26](../../../../.scratch/ai-assistant/issues/26-hybrid-search.md)要求在相近编号及权限干扰下联合查证，遵循 [ADR 0002](../../adr/0002-evidence.md)。

## 变更内容

以 PostgreSQL 和 pgvector 在授权版本内进行编号、中文词法、语义召回和排名融合。保留问题和明确编号，按需重排，失败时复核权限并标记降级。按位置补同项上下文，经已有证据入口核验。

## 变更范围

Knowledge 模块、AI API 受控装配和集成测试、受影响的现行文档、本票及工作区依赖。依照[已确认入口](0002-spec.md)和 [T14](../tasks.md)，按下列公开行为验证。

- Integration Test 通过 Knowledge 的索引和查询入口、Model 受控出站及固定 R2 授权样本，测四路 Recall@2、Precision@2、首个正确排名，检查代词、同义词、编号及邻块边界。仅证明合成样本检索。
- Integration Test 经助手消息、SSE、快照及证据 API 核对交付，捕获重排和推理请求，注入撤权和重排失败。不能证明真实授权及供应商质量。
- Static Analysis、Build Verification 覆盖两个包及调用方、类型、依赖方向、文档链接与目录。

## 不涉及范围

独立搜索引擎、向量模型换代、全量统计、真实 IAM 和 File 接入、其他文件格式。索引切换与回退留给工单 27。

## 影响分析

Knowledge 仅新增 `@nexus/model-contracts` 工作区依赖，数据库连接由外部装配。AI API 开发依赖引入 PGlite 及 pgvector 进行无服务回归，合并集成分支后复用工作区已选的 postgres 3.4.7 连接独立 PostgreSQL。默认宿主不启用检索，只处理隔离合成数据。

## 最终实施结果

[固定样本与助手集成测试](../../../../nodejs/services/ai-api/test/retrieval.test.mjs)从缺少索引入口、追问未接入、重排未发送、助手仅发生一次推理开始。现通过 4 项 Integration Test。用 PostgreSQL 16.14 + pgvector 0.8.2 和 PGlite 0.6.4 + pglite-pgvector 0.2.0 分别复验，结果一致。

每题一个正确的获准文件版本和源行。按测试的 7 题顺序列首个正确排名，缺席记为「—」。召回率按前两名命中题数除以题数，精确率按其中正确条数除以实际返回条数。

| 通道 | Recall@2 | Precision@2 | 首个正确排名 |
| --- | --- | --- | --- |
| 精确 | 3/7 | 3/4 | 1、1、1、—、—、—、— |
| 中文词法 | 5/7 | 5/8 | 1、1、—、1、—、1、1 |
| 向量 | 5/7 | 5/11 | 3、1、—、1、1、1、1 |
| 带编号条件的 RRF | 7/7 | 7/9 | 1、1、1、1、1、1、1 |

- 同型号对照中 30 份干扰文档可占满前 20 个向量候选。按 24 的成员入口检索后，重排与推理请求均不含干扰内容、旧版本和相近编号。改写保留原文，补全仅同一条目。非法重排结果或断连后仅使用仍获授权的融合结果，取消与权限失效单独处理。
- [助手工具](../../../../nodejs/services/ai-api/src/retrieval.ts)按执行绑定索引，按用途装配 Model。通过公开 HTTP 和 SSE 检查降级、核验源行和撤权后 403。19 的文本解析移到同包 text.ts，避免公开入口与检索文件循环引用，原有导出保持兼容。
- Node 24.19.0、pnpm 10.33.4。在 nodejs 执行下列命令。知识库和 API 包独立构建、依赖检查、类型与 56 项测试通过。对照数据库仅使用临时容器和随机租户。文档检查覆盖本票 Markdown 的本地链接、目录及空白。

```sh
pnpm install --frozen-lockfile
pnpm check:deps
pnpm -r --workspace-concurrency=1 --filter '...@nexus/knowledge-core' --fail-if-no-match run build
pnpm -r --workspace-concurrency=1 --filter '...@nexus/knowledge-core' --fail-if-no-match run typecheck
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/knowledge/core/test/*.test.mjs services/ai-api/test/*.test.mjs
# 设置 NEXUS_R2_TEST_URL 指向独立的隔离测试数据库后复验
node --test --test-isolation=none services/ai-api/test/retrieval.test.mjs
```

R2 采用五维合成语义特征和受控重排，无生产质量、吞吐量或时延结论。真实 IAM 委派和 File 逐版本授权仍为 **BLOCKED**。本票仅覆盖 T14 的混合检索部分，不覆盖换代与回退。

合并 `6792f52` 后保留任务恢复与反馈诊断，检索工具及模型发送沿用安全遥测。独立数据库测试改用集成分支已有的 postgres 3.4.7，去除最初的 pg 开发依赖。驱动对已编码 JSON 自动序列化导致数组被识别为字符串，改以 text 接收绑定参数后显式转 jsonb。重新执行构建、类型和依赖检查，配置 `ASSISTANT_TEST_DB` 指向临时 PostgreSQL，在上述回归命令末尾加入 `scripts/check-telemetry.test.mjs`，63 项全部通过。独立 PostgreSQL 的 4 项复验全部通过。
