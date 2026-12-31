# 0029 工单 25 知识来源同步

## 变更背景

[工单 25](../../../../.scratch/ai-assistant/issues/25-source-sync.md) 基线 c5343c8，已有 [20 的持久读取](0024-20-file-processing.md)与 [24 的知识库范围](0028-24-knowledge-scope.md)。按 [ADR 0002](../../adr/0002-evidence.md)，新版本出现后必须独立复核版本与授权。

## 变更内容与范围

在 Knowledge 的隔离单租户来源适配器中重读带修订的完整合成状态，处理通知与定期对账。助手显式请求库内文件的最新版本时接入持久解析、等待与交付复核。涉及 Knowledge、Assistant、AI API、契约、测试与现行文档。

## 不涉及范围

不改 File 内部、IAM、ADR 或索引代次，不创建统计清单，不从分页推断全量，不接入真实资料或开放生产入口。

## 影响分析

沿用工作区现有依赖。依照[确认入口](0002-spec.md)与 [T12](../tasks.md) 做 Integration Test。通过管理成员与获准检索范围观察重复、乱序、漏发、改名、版本、标签、子树、删除和还原。通过消息 API、任务、模型出站与引用观察最新版本等待、固定版本和交付前复核。只验证隔离合成资料，真实 IAM 和 File 权限、可靠通知与权威对账联调为 BLOCKED。执行受影响包及调用方构建、类型、依赖、测试与文档检查。

## 最终实施结果

同步到 d195ef8 后依照工单 36 保留助手配置绑定与交付复核。未增加包依赖。

- [来源测试](../../../../nodejs/modules/knowledge/core/test/source-sync.test.mjs)从缺少入口开始。用单租户修订重读完整合成状态，处理重复、乱序、漏发、改名与多重关联，拒绝跨租户、分页和落后于通知的结果。原先未同步时返回空集合，调整为无法确认范围。模拟周期对账失败、重试和停止，覆盖删除还原与规则和授权变更。
- [应用测试](../../../../nodejs/services/ai-api/test/latest.test.mjs)从消息拒绝最新选择开始。通过 knowledgeBases 的 latestFileId 显式选择单个文件。沿用 File 启动 V1 的原授权和版本，最新 V2 未就绪时不调用模型，完成后定位原行。注入模型返回后异步授权期间新增 V3 的场景，首次错误地完成了 V2，增加授权后的修订和版本复核后拒绝交付。若最新版本发生变化，旧任务失效，用户可重新查询。
- 来源状态仅保留在受信合成宿主内存，重启先对账。定期重读与受控通知仅验证本地收敛。真实 T10、File 可靠增量与权威状态联调仍为 **BLOCKED**。现有[组织接口](../../../file/organization/openapi.yaml)的局部配置修订不足以表达文件状态水位。未启用真实站点、自动解析自然语言意图或新增前端入口。

### 复现

在 nodejs 目录按[工作区说明](../../../../nodejs/README.md)使用 Node 24.19.0、pnpm 10.33.4，将 ASSISTANT_TEST_DB 指向仅回环可达的临时 PostgreSQL 16。

```sh
pnpm install --frozen-lockfile
pnpm -r --filter '...@nexus/knowledge-core' --filter '...@nexus/assistant-core' --fail-if-no-match list --depth -1
node scripts/check-deps.mjs
for module in modules/knowledge/core modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -b "$module"
  node_modules/.bin/tsc -p "$module" --noEmit
done
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/{assistant,knowledge}/core/test/*.test.mjs services/ai-api/test/*.test.mjs scripts/check-telemetry.test.mjs
```

三个受影响包的独立构建、类型、依赖检查通过。Unit Test、Integration Test 与遥测检查共 93 项通过，零跳过。新增六项。改动 Markdown 的目录、本地链接、两份 OpenAPI YAML 解析和本地引用均通过。
