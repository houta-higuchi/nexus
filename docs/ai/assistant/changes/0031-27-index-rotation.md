# 0031 工单 27 向量索引换代

## 变更背景

基线 `cfd4414` 已含 [26 的混合检索](0030-26-hybrid-retrieval.md)与 [19 的引用核验](0023-19-grounded-answer.md)。[工单 27](../../../../.scratch/ai-assistant/issues/27-index-rotation.md)要求同维异空间模型切换、增量追平与安全回退，遵循 [ADR 0002](../../adr/0002-evidence.md)。

## 变更内容与范围

Knowledge 按租户和库维护索引代次与读指针。按受信来源水位、获准版本和验证结果控制发布与回切。AI API 使用查询入口接入助手工具。同步本票、测试和受影响的现行文档。

## 不涉及范围

不修改原件、现有授权要求和历史定位，不根据维度推定模型兼容，不接入生产服务，不变更 ADR。

## 影响分析

复用既有 Model 契约与 PostgreSQL、pgvector，无新增包依赖。仅扩展 knowledge Schema，合成宿主显式装配。依照[已确认入口](0002-spec.md)和 [T14、T15](../tasks.md) 验证。

- Integration Test 通过 Knowledge 的构建、验证、发布、查询和受控 Model 出站，检查同维模型并发隔离、版本及授权增量、故障回切。不能证明实际模型质量及生产规模性能。
- Integration Test 通过助手消息、SSE、快照与历史证据 API 检查原版本和位置、撤权拒绝。仅采用隔离合成数据，不能代替真实 File 和 IAM 联调。
- Static Analysis、Build Verification 对受影响包及调用方执行依赖、类型、构建和文档检查，运行相关 Unit Test 和 Integration Test。

## 最终实施结果

Knowledge、AI API 独立构建、类型和依赖检查通过。检索测试在独立 PostgreSQL 与 PGlite 各通过 8 项，含 4 项换代场景。

[受控装配与集成测试](../../../../nodejs/services/ai-api/test/retrieval.test.mjs)先暴露缺少换代入口、构建中成员退出仍使用原快照、已失权的旧片段可命中、未执行评测也能发布的问题。

- [换代管理](../../../../nodejs/modules/knowledge/core/src/rotation.ts)在 knowledge Schema 中持久化每代空间、维度、任务标识、水位、验证结果和每库读指针。后台复用已完成的版本，水位变化时最多尝试四轮，未追平则停止。过期构建无法覆盖同代的新任务。发布和回退共用同一条件写入。
- 同为五维的受控模型使用不同的特征排列。暂停一次查询，在重新创建的管理对象读取指针后继续旧查询，两次各自只发往匹配的空间。新模型故障时不切往旧模型。版本和权限变更后旧代须追平并再次通过检索评测。
- [助手装配](../../../../nodejs/services/ai-api/src/retrieval.ts)只要求提供 search 方法。候选由用户权限、当前索引范围及已验证版本共同限制。切换和回退后均可重新打开同一证据，核对文件 a 的 v2 第 2 行。撤销用户权限后返回 403。
- 此处仅验证单个合成库的公开管理与检索方法，默认宿主不开放远程换代。真实 IAM 委派、File 权威版本和权限水位联调仍为 **BLOCKED**。不推断生产吞吐、供应商质量或真实数据可用性。

### 复验步骤

按[工作区说明](../../../../nodejs/README.md)在 nodejs 目录使用 Node 24.19.0、pnpm 10.33.4。设置 NEXUS_R2_TEST_URL 和 ASSISTANT_TEST_DB 指向回环隔离的 PostgreSQL 16.14 及 pgvector 0.8.2。回归使用 [page-reader](../../../../fast-api/page-reader/README.md) 的 NEXUS_PAGE_READER、TESSDATA_PREFIX 与本机隔离分析镜像的 ANALYSIS_TEST_IMAGE。

```sh
pnpm install --frozen-lockfile
pnpm check:deps
pnpm -r --workspace-concurrency=1 --filter '...@nexus/knowledge-core' --fail-if-no-match run build
pnpm -r --workspace-concurrency=1 --filter '...@nexus/knowledge-core' --fail-if-no-match run typecheck
OTEL_TRACES_SAMPLER=always_off node --test services/ai-api/test/retrieval.test.mjs
unset NEXUS_R2_TEST_URL
OTEL_TRACES_SAMPLER=always_off node --test services/ai-api/test/retrieval.test.mjs
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/knowledge/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

首次把独立 PostgreSQL 的检索测试放进共享进程时，初始化语句超时导致公共准备失败。保持语句超时设置，将独立 PostgreSQL 复验单独运行，合并回归用 PGlite 跑检索，其他持久任务仍使用临时 PostgreSQL。Knowledge、AI API 与遥测合计 144 项全部通过，零跳过。检查四份 Markdown 的 91 条本地链接、目录和空白，均通过。

合并 `aa4a5d1` 后保留工单 32 的文件样本与演示装配。设置独立 PostgreSQL 检索与页面解析变量，执行 `node --test --test-concurrency=1 modules/knowledge/core/test/pages.test.mjs services/ai-api/test/retrieval.test.mjs`，9 项通过，零跳过。
