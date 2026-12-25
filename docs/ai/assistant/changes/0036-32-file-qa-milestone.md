# 0036 工单 32 首个正式里程碑回归

## 变更背景

基线 `a105fad`。[工单 32](../../../../.scratch/ai-assistant/issues/32-file-qa-milestone.md)依赖 [21](0025-21-page-reader.md) 与 [31](0035-31-revocation.md)。[T16](../tasks.md) 需把版本等待、重启、核验、撤权与 R4 放在同一条路径上观察。28、29 首轮浏览器 PDF 等待引用超时也影响该路径。

## 变更内容与范围

按[确认的入口](0002-spec.md)补充助手浏览器、API 与独立 Worker 的 Integration Test。回环演示只使用隔离合成数据。按复现结果处理首轮 PDF 问题，同步当前文档及工单。

## 不涉及范围

不改真实 IAM、File、生产宿主、ADR 或权限策略，不以本场景取代附件、格式、索引和 T10 专项验收。

## 影响分析

沿用锁定依赖。浏览器核对选择、等待、答复和原文。HTTP、SSE、受控 File 与模型端口核对同一执行的恢复、调用及授权，覆盖重复或丢失通知、补充和取消。合成边界不能证明真实委派、File Admin 或下载。Static Analysis 和 Build Verification 覆盖受影响应用、宿主、依赖与文档。

## 最终实施结果

隔离环境验证通过，正式 T16 仍为 **BLOCKED**。Python 编译、5 项测试和进程管道通过，Node 依赖规则、两个包的独立构建与类型检查通过，57 项后端测试均通过且无跳过。Vue 类型检查、构建、PDF 与图片场景和新增 T16 场景通过。四份 Markdown 共 37 条本地链接及目录检查通过。

### 隔离验证

- [T16 浏览器](../../../../apps/ai-assistant/test/tasks.test.mjs)首次请求里程碑来源返回 404。增加只接受父进程控制的[合成装配](../../../../nodejs/services/ai-api/test/milestone.mjs)。在 375 像素 Chrome 经 BFF 选择图文手册 V3。V2 为 60℃，V3 同页还有 E002 的 85℃，另一份无权 PDF 的 E001 为 95℃。仅选中资料按指定版本读取，没有用向量排序，本次不能证明相似度排名。断开首次 SSE 后等到快照显示正在解析，核对 Worker 未发送模型请求。终止 Worker、发布 V4 并另起 Worker。并发和重复唤醒只读取一次就绪 V3，单次推理只含 E001 的 75℃。用提交所得 Run ID 关联实际读取、SSE 和点击的引用地址，再用证据 ID 核对模型出站与回答。原会话只有一段事实、一条完成通知，解码预览并核对第 32 页原文和区域。按完成水位重连没有重复帧。
- 事故原因追问保留 `noMatch` 与零出站。原提示只要求调整条件，现明确说明缺证及可补充的材料。显式最新通过另一会话 HTTP 的 `latestFileId` 指定。V4 未就绪只等待。幂等补充与取消、丢失就绪通知后再次扫描，只续答获补充的任务一次，引用 V4 的 80℃，另一任务保持取消。再启动 V3，等待时同时撤销已答与未答任务的原版权限。复扫无读取或模型发送，历史搜索及任务清单不再包含受限内容，原会话、引用预览、执行及 SSE 均返回 403，V4 仍可读。
- [28](0032-28-source-comparison.md)、[29](0033-29-regeneration.md)的冷启动问题。在本机通过原 `readPageSample` 连续两次调用 PDF 生成器，约 5027、5046 毫秒时进程被 SIGTERM 终止，读取异常映射为 unavailable。直接运行同一生成器得到 11774 字节，耗时 5.586 秒，超过原样本生成的 5 秒。历史运行没有子进程证据，不能证明每次原因一致。[生成器](../../../../fast-api/page-reader/sample.py)新增整批输出，先观察到不支持 bundle，再通过五项 Python 测试。合成 Worker 启动时一次准备文件，上限 30 秒、1 MiB，失败时不领取任务。处理仍按版本逐次授权，保留解析 20 秒、任务 25 秒及浏览器等待 20 秒限制。测试子进程不再继承父进程的 Node 测试参数。
- **BLOCKED**　[真实 T10](0035-31-revocation.md)及[File Admin 启动](0022-18-file-launch.md)尚未接通。只验证受控模型、合成 File 与账号，真实 IAM 委派、File 逐版本授权与下载未验证。下载仅单独回归 file-access 的受控协议，没有给演示增加下载接口。T16 正式验收仍阻塞。

### 复现

按[应用说明](../../../../apps/ai-assistant/README.md)使用 Node 24.19.0、pnpm 10.33.4，在两端各执行 `pnpm install --frozen-lockfile --offline`。使用回环临时 PostgreSQL 16 的 ASSISTANT_TEST_DB 与 OTEL_TRACES_SAMPLER=always_off。按[页区说明](../../../../fast-api/page-reader/README.md)配置 NEXUS_PAGE_READER 和 TESSDATA_PREFIX，执行 uv 冻结同步、compileall、unittest 和 PDF 管道。随后在 nodejs 执行以下命令。

```sh
pnpm -r --filter '...@nexus/ai-api' --fail-if-no-match list --depth -1
node scripts/check-deps.mjs
for module in packages/file-access services/ai-api; do
  node_modules/.bin/tsc -b "$module"
  node_modules/.bin/tsc -p "$module" --noEmit
done
node --test --test-isolation=none packages/file-access/test/*.test.mjs packages/agent-runtime/test/{continue,resume}.test.mjs modules/assistant/core/test/tasks.test.mjs modules/knowledge/core/test/pages.test.mjs services/ai-api/test/{tasks,file-reads,controls,stream,latest,launch}.test.mjs
```

在 apps/ai-assistant 执行 `pnpm typecheck`、`pnpm build`、`node --test --test-name-pattern 从同版引用 test/tasks.test.mjs` 和 `node --test --test-name-pattern T16 test/tasks.test.mjs`。

### 合并复验

合入 `cfd4414` 后保留应用说明中的个人记忆与里程碑回归两节。重新冻结安装 Node 依赖，按上文复查 ai-api 构建、类型和依赖规则，执行 `node --test --test-isolation=none services/ai-api/test/{file-reads,latest,controls,tasks,memory}.test.mjs`，27 项通过。应用类型和构建通过，`node --test --test-concurrency=1 --test-name-pattern 'T16|从同版引用' test/tasks.test.mjs` 两项通过，无跳过。复核四份 Markdown 的 39 条本地链接均可解析。
