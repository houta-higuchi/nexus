# 0035 工单 31 撤权全链路验证

## 变更背景

基线 `c6c34f6`。[工单 31](../../../../.scratch/ai-assistant/issues/31-revocation.md)依赖 11、28、29。核对 IAM 集成分支 `1d4ea1b`，33 已提供受控单记录委派，42、43 未验收。[File 逐资源授权](../../../file/authorization/changes/0002-defer.md)尚未接入。

## 变更内容与范围

按[已确认入口](0002-spec.md)、[T10、T15](../tasks.md)和 [ADR 0002](../../adr/0002-evidence.md)补充 Node.js 授权接入与隔离验证，修复撤权后仍能交付的路径。同步当前说明、测试和工单。

## 不涉及范围

不修改 IAM、File、独立审计、ADR 或权限规则，不开放真实资料、下载路由或机器身份替代用户的路径。

## 影响分析

沿用现有包，使用 IAM 33 已公开的源端单记录委派协议。不把记录委派当作 File 文件版本许可。无新增运行依赖。

- Integration Test 通过个人会话 HTTP、SSE、工具、模型和重排请求观察预热、撤权、历史分支、派生、搜索、引用、故障与恢复。持久读取从 Worker 对账与 HTTP 观察。
- Integration Test 通过文件操作和 IAM HTTP 传输端口验证源端委派与缓存下载。受控响应只验证消费侧，真实用户委派、File 版本和下载仍需独立联调。
- Static Analysis 与 Build Verification 检查受影响包、依赖、文档和工作树。

## 最终实施结果

### 隔离验证

- [会话与检索](../../../../nodejs/services/ai-api/test/comparison.test.mjs)首次复现已撤权的设备记录曾进入追问上下文，追问自身只引用手册，快照仍返回 200。现按每轮实际保留和摘录的历史递归复核，关联快照、回放、引用和派生请求被拒绝，独立兄弟分支仍可读。单一来源授权异常原本令搜索返回 500，现隔离受影响的会话，直接读取返回 503。恢复后旧版许可仍被撤销时拒绝比较回答。另以两个用户共用同一 PGlite 索引捕获重排、推理请求，在嵌入、重排返回时分别撤权，下一次发送未发生。
- [持久读取](../../../../nodejs/services/ai-api/test/file-reads.test.mjs)按同一版本共享解析缓存。切换用户，在 Worker 等待任务授权时单独撤销启动来源的版本许可，首次观察到两次模型发送。增加版本复核后仅预热用户有一次发送，另一用户未取得任务或快照。另回归了[启动](../../../../nodejs/services/ai-api/test/launch.test.mjs)、等待撤权及最新版本变化。
- [身份客户端](../../../../nodejs/packages/file-access/src/iam.ts)增加 IAM 33 源端签发。按公开单记录协议精确核对决策、主体、记录、用途和允许的读取计划。[受控协议测试](../../../../nodejs/packages/file-access/test/iam.test.mjs)通过文件操作下载时逐次申请证明，验证源端撤权、目标版本撤权、错误绑定、缺失证明和故障均不能取得已缓存内容。真实站点没有启用签发或下载。
- **BLOCKED**　IAM 集成 `1d4ea1b` 的 33 是隔离质量报告附件，41 只面向 File 批量操作。42、43 尚未在该分支验收。缺少 AI 应用的已登记用途、File 指定版本的目标授权与下载接入。真实委派、文件预热和下载仍须按 T10 在隔离环境重跑，前两项保留未勾选。没有改 IAM 或 File。

### 验证命令

在 nodejs 使用 Node 24.19.0、pnpm 10.33.4，按[说明](../../../../nodejs/README.md)设置 ASSISTANT_TEST_DB 指向专用、仅回环可达的临时 PostgreSQL 16。

```sh
pnpm install --frozen-lockfile --offline
pnpm -r --filter '...@nexus/assistant-core' --filter '...@nexus/file-access' --fail-if-no-match list --depth -1
node scripts/check-deps.mjs
for module in packages/file-access modules/assistant/core services/ai-api; do
  node_modules/.bin/tsc -b "$module"
  node_modules/.bin/tsc -p "$module" --noEmit
done
OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none packages/file-access/test/*.test.mjs modules/assistant/core/test/*.test.mjs services/ai-api/test/*.test.mjs
```

受影响的三个包独立构建、类型和依赖检查通过。首轮 124 项通过，仅缺独立计算镜像变量的一项跳过。使用已有开发镜像执行 `ANALYSIS_TEST_IMAGE=$(docker image inspect -f '{{.Id}}' nexus-analysis:dev) node --test --test-isolation=none --test-name-pattern '独立 Runner' services/ai-api/test/temperature-analysis.test.mjs`，该项通过。四份文档 49 条本地链接、目录和空白检查通过。

同步集成 `83031a9` 后，在 nodejs 运行 `node_modules/.bin/tsc -b services/ai-api` 和 `node --test --test-isolation=none modules/assistant/core/test/evidence.test.mjs services/ai-api/test/{file-reads,comparison,latest}.test.mjs`，29 项通过。合并后的 51 条本地链接有效。
