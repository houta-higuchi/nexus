# Nexus 企业 AI 助手 · NestJS 后端

这里是 Nexus 的 Node.js 工作区。使用 TypeScript、NestJS 和 Fastify 承载 AI 服务，在合成环境以 Pi Agent Core 驱动主 Agent。首个正式里程碑是从 File Admin 选择文件提问，并通过回答中的引用打开对应版本的原文。

**当前状态**　`pnpm start` 只启动回环查询探针。个人会话、知识检索、工具与模型治理、记忆和评测由独立的演示或测试入口装配。持久任务、记忆与检索可在专用 PostgreSQL 16 和 pgvector 上复验。另有独立的 `services/model-probe` 用于验证模型适配器替换。

[全量回归与外部阻塞](../docs/ai/assistant/tasks.md)列出数据库、页区解析、隔离 Runner 和两个前端的复验命令。默认工作区测试会跳过未配置环境的专项用例。仅使用合成资料，个人会话的[隔离 IAM 接入](../docs/ai/assistant/sso.md)仅覆盖五个用户入口，[指定文件问答](../docs/ai/assistant/changes/0095-milestone-t16.md)另在隔离环境通过真实 SSO、IAM 和 File 验证。企业资料和实际模型供应商尚未接入。

## 个人会话

隔离 IAM 站点由 [personalSession](services/ai-api/src/session.ts) 限定普通提问。两个站点的 Guard 将令牌与包含 method、path、forwarded、body 的请求对象传给会话校验器，按 Fastify 路由模板独立决策。构建 AI API 后执行 `node --test --test-concurrency=1 services/ai-api/test/{iam,assistant,admin}.test.mjs` 复验受控入口、异常决策和合成登录。

安装依赖后执行 `pnpm --filter @nexus/assistant-core build`、`pnpm --filter @nexus/ai-api build` 和 `node --test services/ai-api/test/assistant.test.mjs`。通过 `node services/ai-api/test/demo.mjs` 启动单进程合成 BFF 与个人会话 API。该入口与默认的 `pnpm start` 相互独立。浏览器和 HTTPS 站点配置见[助手运行说明](../apps/ai-assistant/README.md)，约束见[会话设计](../docs/ai/assistant/design.md)。

## 从哪里开始

| 要做的事 | 入口 |
| --- | --- |
| 了解模块职责、授权和依赖 | [总体架构](../docs/ai/architecture.md) · [架构取舍](../docs/ai/adr/0001-runtime.md) |
| 新增 NestJS 模块、接口或工具 | [本目录开发规范](AGENTS.md) · [仓库规范](../AGENTS.md) |
| 理解提问、等待和恢复 | [会话设计](../docs/ai/assistant/design.md) · [运行时](../docs/ai/agent-runtime/design.md) · [接口草案](../docs/ai/assistant/openapi.yaml) |
| 装配 Local 工具与合成设备 | [工具目录与执行入口](../docs/ai/tool/design.md) · [Pi 查询和拒绝用例](modules/tool/core/test/device.test.mjs) |
| 规划开发与验收 | [开发规格](../.scratch/ai-assistant/spec.md) · [分阶段验收](../docs/ai/assistant/tasks.md) |

## 代码放在哪里

工作区按宿主、业务模块和可复用组件组织。

| 目录 | 职责 |
| --- | --- |
| `services/` | 装配 API、Worker 和迁移宿主。API 使用 NestJS 与 Fastify |
| `modules/<业务>/core/` | 按业务用例组织实现，管理模块自己的数据与规则 |
| `modules/<业务>/contracts/` | 有跨模块消费者时提取公开接口、DTO、运行时 Schema 和业务错误 |
| `packages/` | 存放 Agent Runtime、File 授权适配器等可复用技术组件 |

例如，增加“按版本读取手册”时，Knowledge 负责读取用例。HTTP 控制器和 Agent 工具都调用该用例，宿主负责注入 File 客户端和当前执行所需的可信上下文。日后将 Knowledge 拆出部署时，调用方仍依赖同一公开契约。

## 本地开发与验证

在本目录使用 Node.js 24.19.0 和 pnpm 10.33.4。使用 nvm 时运行 `nvm use`，使用 Corepack 时运行 `corepack enable`。工作区锁定 TypeScript 5.9.3、NestJS 12.7.6、Fastify 5.12.10。Pi Agent Core 和 Pi AI 使用 `@earendil-works` 下的 1.11.0，由 `packages/agent-runtime` 直接声明。

干净检出后执行以下命令。类型检查和测试依赖构建生成的声明及 JS 文件。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/model-contracts build
pnpm --filter @nexus/model-core build
pnpm --filter @nexus/probe-contracts build
pnpm --filter @nexus/probe-core build
pnpm --filter @nexus/agent-runtime build
pnpm --filter @nexus/tool-core build
pnpm --filter @nexus/knowledge-core build
pnpm --filter @nexus/ai-api build
pnpm build
pnpm typecheck
pnpm check:deps
pnpm test
pnpm start
```

在另一个终端发起查询。应返回 `{"code":"E001","limitCelsius":75}`。编号为 E 加三位数字，样本外的编号返回空上限。仅用于本地装配验证。

```sh
curl -fsS -H 'content-type: application/json' -d '{"code":"E001"}' http://127.0.0.1:3000/probe
```

- `pnpm build` 先执行依赖检查，再按包关系构建。单包 `build` 使用 `tsc -b`，会按工程引用补建依赖。
- `pnpm test` 运行所有包和依赖规则样例。单独运行契约或实现的单元测试可使用 `pnpm --filter @nexus/probe-core test` 等命令。宿主 HTTP 装配测试用 `pnpm --filter @nexus/ai-api test`，需要能绑定本地随机端口。
- 新包使用独立 `package.json`、`tsconfig.json` 和 `src/`，通过 `exports` 的根入口公开编译产物。沿用示例包的 `build`、`typecheck`、`test` 脚本，内部依赖同时登记 `workspace:*` 与 `references`。静态检查按上表目录发现包，结合 dependency-cruiser 的编译前依赖图检查源码与清单。

## 模型选择与出站控制

在宿主的每次 Run 中使用 `createAgentModel(options)` 创建 `AgentPorts.model`。合成样例见[设备工具集成测试](services/ai-api/test/model.test.mjs)。其他用途由宿主使用 `@nexus/model-core` 的 `createModelSession(options)` 装配，业务模块只消费 `@nexus/model-contracts` 的 `ModelSession<T>.invoke(input, signal)`。各执行、用途的会话独立。

受信配置提供选择、路由、部署与修订。宿主逐次提供授权判断、资料等级、通知接收器和受控发送端。详见[模型边界](../docs/ai/model/design.md)。执行 `pnpm --filter @nexus/model-core test` 验证选择、出站捕获及索引空间，执行 `pnpm --filter @nexus/ai-api test` 验证工具返回后切换与停止。默认启动未启用模型。

## 模型限额与用量

同一进程内的执行共享 `@nexus/model-core` 的 `createModelLedger` 返回值。宿主为 `createAgentModel` 或 `createModelSession` 传入 `metering: { ledger, userId, runId, reserveTokens }`，从可信上下文取得标识与本次 Token 上界。示例见[限额与核对测试](modules/model/core/test/usage.test.mjs)和[工具执行后的流式中断](services/ai-api/test/model-usage.test.mjs)。

部署设置 `pool` 和 `price`，适配器在 `send(request, signal, call)` 中于展示任何内容前调用 `call.firstToken()`，用 `call.report({ inputTokens, outputTokens })` 报告本次实际总数。仅对确认安全的暂时故障抛出 `ModelTransientError`。具体口径与本地存储限制见[模型设计](../docs/ai/model/design.md)。构建后在关闭追踪采样的环境执行以下检查。

```sh
OTEL_TRACES_SAMPLER=always_off node --test --test-concurrency=1 modules/model/core/test/*.test.mjs services/ai-api/test/model*.test.mjs
```

## Pi 动态工具原型

按上面的步骤构建后，运行 `pnpm --filter @nexus/agent-runtime test` 和 `pnpm --filter @nexus/ai-api test`。前者捕获同一 Run 每轮送往受控模型的指令、工具 Schema 和历史，后者从本地 HTTP 入口验证实际设备查询、拒绝调用及 Pi 的流式事件。

`createApp(probe, setup)` 在每个请求中向 `setup` 提供设备工具。测试注入本地模型、逐轮上下文和事件接收器后，`POST /probe/agent` 接受与 `/probe` 相同的编号，返回完整合成答案。默认启动不提供受控模型，该路径返回 404。此处只观察进程内事件，未对外推送模型文本。见[原型记录](../docs/ai/assistant/changes/0006-02-pi.md)。

## 持久读取任务

在 `nodejs/` 构建 ai-api 后，准备专用的临时 PostgreSQL 16 数据库，设置 `ASSISTANT_TEST_DB` 为连接 URL。迁移使用专属 `assistant` Schema，演示用户需要在隔离数据库中建 Schema 及读写本模块表的权限。仅使用合成数据库，测试会保留任务，测试后销毁该临时实例。未设置变量时需要数据库的测试会跳过。

```sh
node --test --test-concurrency=1 packages/agent-runtime/test/continue.test.mjs modules/assistant/core/test/tasks.test.mjs services/ai-api/test/tasks.test.mjs
node services/ai-api/test/demo.mjs 3001 tasks
# 另一个终端，使用相同的数据库
node services/ai-api/test/task-worker.mjs
```

启动后见[浏览器步骤](../apps/ai-assistant/README.md)。默认回环演示和真实站点均不启用任务存储。`openReadTasks(url)` 由 Assistant Core 导出，显式调用 `migrate()` 建表，关闭时调用 `close()`。宿主用 `createAssistantApp({ session, readTasks: { store, plan, visible } })` 装配。Worker 调用 `store.notify(worker, call)` 处理共享需求的通知，省略 call 可扫描未决记录，`store.reconcile(worker, runId)` 处理单项。宿主提供 `check`、`lookup`、`resume` 端口，分别核验最新身份、范围、预算与补充条件，按原版本查询就绪结果，以及返回已核验的答复。见[合成装配](services/ai-api/test/task-demo.mjs)。

同一 `tasks` 演示还会把个人会话和普通轮次终态写入 `assistant.conversations` 与 `assistant.answers`。单个 API 进程首次按用户载入，执行中不支持横向扩容。测试时在本目录执行 `node --test services/ai-api/test/library.test.mjs`，设置上述变量可覆盖重启和清除。默认内存演示不跨进程保存。详见[会话管理](../docs/ai/assistant/design.md)。

## 指定文件版本的持久读取

只用隔离合成 PostgreSQL 16 和本地回环演示。沿用上节的 `ASSISTANT_TEST_DB`。按本目录步骤构建后执行以下命令，浏览器操作见[助手说明](../apps/ai-assistant/README.md)。

```sh
node --test --test-concurrency=1 modules/knowledge/core/test/{processing,structured,table}.test.mjs services/ai-api/test/file-reads.test.mjs
node services/ai-api/test/demo.mjs 3001 file-wait
# 另一个终端，使用相同数据库。提交问题后按需执行一次对账。
node services/ai-api/test/file-wait.mjs
```

同一个 `file-wait` 演示用 Knowledge 的 `structuredParser` 和 `findStructuredLimit` 核验 DOCX、PPTX、Markdown、TXT 的同版位置。见[格式范围及限制](../docs/ai/knowledge/processing.md)。结构化解析和表格共用本地 Office 读取器。切换解析修订后需重新提交任务，Worker 与 API 使用相同修订。

[装配示例](services/ai-api/test/file-wait.mjs)使用 `openReadTasks` 和 `openFileProcessing(url, parser)`，分别调用 `migrate()` 与 `close()`。后者使用独立的 knowledge Schema。可在两端设置相同的 `ASSISTANT_TASK_SCOPE` 隔离本次演示。处理结果与通知会保留，请在结束后销毁临时数据库。

[createFileReads](services/ai-api/src/file-reads.ts) 只为受信启动的固定版本装配。宿主注入任务存储、解析器与存储、共享范围、启动校验、授权检查、读取、定位和受控发送端口。将返回的 `readTasks` 与相同的 `launches` 传给 `createAssistantApp`，Worker 运行 `reconcile()` 扫描本范围的未决任务，或用 `store.notify(worker, call)` 处理单一版本通知。格式适配器提供有修订号的 `parse(input, signal)` 和 `find(document, question)`。合成演示按内容类型处理纯文本和 [CSV、XLSX 表格](../docs/ai/knowledge/tables.md)，API 与 Worker 需要相同的解析修订。见[共享规则](../docs/ai/knowledge/processing.md)和[证据恢复](../docs/ai/assistant/evidence.md)。默认站点不启用。真实 IAM 和 File 的[隔离 T10](../docs/ai/assistant/changes/0094-revocation-t10.md)走独立的指定版本任务入口。

## Pi 断点恢复原型

构建后执行 `node --test packages/agent-runtime/test/resume.test.mjs`。测试通过 [openReadProbe](packages/agent-runtime/src/resume.ts) 装配 Pi 和受控模型。仅在临时目录使用 Node.js 内置 SQLite，进程退出后新实例可以重新打开同一检查点。测试结束删除临时样本。默认 HTTP 宿主不启用该原型。

`start(run, prompt)` 发起合成读取。工具返回字符串表示已完成，返回 `undefined` 表示任务尚未就绪。完成通知调用 `notify(run, callId)`，重启或漏信时调用 `reconcile(run)`。两个入口都通过 `lookup(run, call)` 查询真实的合成任务结果，等待期间不调用模型。见[复现记录](../docs/ai/assistant/changes/0007-03-pi-resume.md)。

## Pi 流式控制原型

在本目录构建后运行 `node --test services/ai-api/test/stream.test.mjs`。测试通过 `createApp(probe, setup)` 注入受控模型，只在回环地址验证以下原型。默认启动不注册这些入口。

- `POST /probe/runs` 提交 `{"requestId":"start","code":"E001"}`，返回 `runId`。同一请求标识重试复用结果，参数改变则返回 409。
- `GET /probe/runs/{id}` 返回运行状态、进度摘要和水位 `sequence`。以此为 `Last-Event-ID` 订阅 `GET /probe/runs/{id}/events`。水位过期返回 410，刷新快照后重订。客户端按 Run 使用契约包的 `applyProbeEvent` 忽略重复帧。SSE 不含模型原文。
- `POST /probe/runs/{id}/commands` 接受 `{"requestId":"s","action":"steer","text":"仅限白班"}`。换为 `followUp` 排队追问，启动后以返回的 `commandId` 查询独立 Run。取消使用 `{"requestId":"stop","action":"cancel"}`，以终态事件或快照确认。各命令独立使用请求标识。

本地单进程仅保留每次执行最近四帧。详见[实验结果和限制](../docs/ai/assistant/changes/0008-04-stream.md)。

## AI Admin 能力目录与工具发布

构建后执行 `node --test services/ai-api/test/admin.test.mjs` 验证 [NestJS 管理入口](services/ai-api/src/admin.ts)。`createAdminApp({ session, catalog })` 接受独立管理会话校验器和当前 Local 目录，逐次检查入口与读取权限。仅 `node services/ai-api/test/admin-demo.mjs` 显式提供本地合成登录，见[运行说明](../apps/ai-admin/README.md)和[工具契约](../docs/ai/tool/openapi.yaml)。默认宿主不开放管理操作。

发布管理还需要 `AiAdmin.Tools.Manage`。构建后执行 `node --test services/ai-api/test/tool-release.test.mjs modules/tool/core/test/stop.test.mjs`。前者通过管理端和助手共用的目录验证同一会话切换版本，后者通过本机隔离的 SQLite 文件验证多实例与重启。见[发布规则](../docs/ai/tool/design.md)和[实际装配示例](services/ai-api/test/tool-release.test.mjs)。

```ts
// session、send、scope 和 catalog 由受信的合成宿主提供。
const tools = catalogToolChat(catalog, question => ({
  tenantId: 'factory', maxCalls: 3, scope: () => scope(question.userId),
}));
const assistant = await createAssistantApp({ session, send, tools });
```

[助手发布](../docs/ai/assistant/admin.yaml) 由 `@nexus/assistant-core` 的 `createAssistantReleases()` 提供。将同一实例作为 `assistants` 传入 `createAdminApp` 与 `createAssistantApp`。两端独立验证身份。管理操作需要 `AiAdmin.Access` 与 `AiAdmin.Assistants.Manage`。构建后执行 `node --test services/ai-api/test/assistant-releases.test.mjs` 验证测试、发布、回滚、审计及停用。

维修助手 `repair` 要求 `Assistant.Access` 和 `Assistant.Repair`。宿主从当前会话取助手与用户，从工具策略取版本与授权，不从请求体接收范围凭据。限定文件模式不附加 Local 工具。

## 受控多轮查询

在此目录构建后执行 `node --test modules/tool/core/test/summary.test.mjs services/ai-api/test/multi-turn.test.mjs`。显式的回环 BFF 演示见[助手说明](../apps/ai-assistant/README.md)。[合成工具设计](../docs/ai/tool/design.md)说明样本和范围。

`createAssistantApp` 在每个 Run 通过受信的 `tools` 选项装配工具，接受固定列表或每轮重新发现的函数。`syntheticChatTools` 限制演示账号和助手，只允许目录内已核验的合成摘要进入回答。真实站点默认不启用。共享的 `ledger` 按主体、Run、轮次和尝试记账，可在宿主注入额度。合成模型以 UTF-8 字节模拟 Token，不代表供应商计量。

## 知识库范围

在本目录执行 `pnpm --filter @nexus/knowledge-core build` 和 `pnpm --filter @nexus/ai-api build`，再运行 `node --test modules/knowledge/core/test/membership.test.mjs services/ai-api/test/knowledge-scope.test.mjs`。受信宿主将 `createKnowledgeDirectory(snapshot, access)` 作为 knowledge 传入管理或助手宿主，见[合成配置](services/ai-api/test/knowledge-demo.mjs)与[访问限制](../docs/ai/knowledge/design.md)。默认宿主无知识库。

## 知识来源对账与最新版本

构建 Knowledge、Assistant、AI API 并设置上文的临时 PostgreSQL 16 变量 `ASSISTANT_TEST_DB`。执行 `node --test --test-concurrency=1 modules/knowledge/core/test/source-sync.test.mjs services/ai-api/test/latest.test.mjs`。见[来源规则](../docs/ai/knowledge/design.md)和[合成装配](services/ai-api/test/latest.test.mjs)。

受信宿主用 `createSourceSync({ tenant, revision, read, bases, access })` 创建单租户来源。提供当前修订、带修订的完整隔离状态、知识库规则及访问检查。启动执行 `await source.reconcile()`，通知调用 `source.notify(event)`，按需用 `const stop = source.schedule(intervalMs, onFailure)` 启动定期对账，退出时调用 `stop()`。给 `createFileReads` 传入同一 source，给助手宿主传入返回的 readTasks 和 `knowledge: source.directory`。Worker 的 reconcile 先更新来源，再扫描持久任务。默认不启用。

## 合成稳定清单与温度统计

构建后运行 `node --test services/ai-api/test/manifest.test.mjs`。[示例](services/ai-api/test/manifest.test.mjs)为 `createAssistantApp` 注入会话和 `statistics(sub, baseId)`。仅对授权的合成库提供独立的清单源，包含当前权限检查、截止点、稳定分页、时钟和指定版本读取。默认不启用。见[覆盖口径](../docs/ai/knowledge/design.md)及[统计接口](../docs/ai/knowledge/openapi.yaml)。

## 混合检索与合成问答

在本目录构建 Knowledge 与 AI API 后，运行 `node --test services/ai-api/test/retrieval.test.mjs`。默认通过 PGlite 在内存中运行 PostgreSQL 与 pgvector。复验独立数据库时，将 `NEXUS_R2_TEST_URL` 设为隔离的临时 PostgreSQL 连接串，使用已提供 vector 扩展的实例。测试会启用扩展、创建 knowledge 表和合成数据，使用新租户隔离每次运行。仅使用可在测试后整体回收的数据库。

[受控装配与 R2 样本](services/ai-api/test/retrieval.test.mjs)演示如何用 `migrateRetrieval(db)` 建表，通过 `createRetrievalIndex` 绑定租户、代次、模型空间及维度，按解析行和所属条目写入指定版本。数据库客户端由宿主传入，应设置语句超时。正常检索只需读权限。向 `createAssistantApp` 同时传入 `knowledge` 与 `retrieval` 后，仅选库的请求启用 [Pi 检索工具](services/ai-api/src/retrieval.ts)。默认启动不配置数据库。见[查询和降级规则](../docs/ai/knowledge/retrieval.md)。

同一测试还覆盖[按库换代](../docs/ai/knowledge/retrieval.md)。通过 `createIndexRotation(db, source)` 为单个租户和库创建管理对象。受信宿主为 source 提供完整水位和获准版本、按版本读取及评测回调。后台先 `refresh(config, embedding)`，评测成功后 `activate(generation)`。回退使用相同入口。将管理对象作为对应库的 `retrieval` 返回值中的 `index`，并配置覆盖两代空间的模型部署。只运行换代测试时执行 `node --test --test-name-pattern=换代 services/ai-api/test/retrieval.test.mjs`。

## 合成反馈与诊断

按[反馈契约](../docs/ai/assistant/openapi.yaml)使用 Vue 提交反馈，从独立管理入口 `GET /api/ai-admin/feedback/{feedbackId}` 查看诊断。需要在同一进程显式共享存储，双方传入各自受信会话校验器。默认回环演示仅提供提交。管理权限和保留范围见[评测设计](../docs/ai/evaluation/design.md)。

```ts
import { createFeedbackStore } from '@nexus/evaluation-core';
import { createAssistantApp, createAdminApp } from '@nexus/ai-api';

const feedback = createFeedbackStore();
const assistant = await createAssistantApp({ session: assistantSession, feedback });
const admin = await createAdminApp({ session: adminSession, feedback });
```

构建后执行 `OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none modules/evaluation/core/test/*.test.mjs services/ai-api/test/feedback.test.mjs scripts/check-telemetry.test.mjs` 检查按轮追踪、敏感标记隔离、授权和遥测声明。演示不对接生产身份、资料或遥测平台。

## PDF、PNG 与 JPEG 的隔离读取

先按[本地进程说明](../fast-api/page-reader/README.md)准备 Python 与两个环境变量。使用同一临时 PostgreSQL 16 和上文 `file-wait` 模式，API 和 Worker 保持一致配置。[格式装配](services/ai-api/test/page-demo.mjs)使用 Knowledge 的 `createPageParser({ python, script, tessdata })`、`findPageLimit` 和 `pagePreview`。不配置 `NEXUS_PAGE_READER` 时不开放这些演示样本。

构建后在本目录运行 `node --test --test-concurrency=1 modules/knowledge/core/test/pages.test.mjs modules/assistant/core/test/evidence.test.mjs services/ai-api/test/file-reads.test.mjs`。另见[浏览器复验](../apps/ai-assistant/README.md)。

## 合成手册与设备上报比较

构建后运行 `node --test services/ai-api/test/comparison.test.mjs`。[回环装配](services/ai-api/test/comparison-demo.mjs)使用来源对账和内存 PGlite 索引。向 `createAssistantApp` 传入 `knowledge`、`retrieval` 和 `allowsSyntheticDevice(userId, assistantId, deviceId)`。最后一项仅为演示设备 E001 明确授权。默认禁用，文件选择和自动范围逻辑不变。浏览器复现见[助手说明](../apps/ai-assistant/README.md)。

## 技能发布与会话调用

冻结安装后单独执行 `pnpm --filter @nexus/skill-core build` 与 `pnpm --filter @nexus/ai-api build`。部署需保留技能模块的 builtins 目录。运行 `node services/ai-api/test/demo.mjs 3001 managed 3002` 启动两个回环应用，共享进程中的技能、助手与工具发布目录。见[技能包限制](../docs/ai/skill/design.md)与[后台操作](../apps/ai-admin/README.md)。运行 `pnpm --filter @nexus/skill-core test` 和 `node --test services/ai-api/test/skills.test.mjs` 覆盖导入、发布、会话组合、资源去重、撤权、回滚与紧急停用。

## 复核隔离计算结果与图表

构建 Tool、Knowledge、Assistant 和 AI API 后，执行 `node --test --test-isolation=none modules/assistant/core/test/analysis.test.mjs modules/knowledge/core/test/daily.test.mjs services/ai-api/test/temperature-analysis.test.mjs`。按[独立开发 Runner](../fast-api/runner-probe/README.md)预构建专用镜像后，可在同一命令前设置 `ANALYSIS_TEST_IMAGE=$(docker image inspect -f '{{.Id}}' nexus-analysis:dev)` 验证实际隔离计算。未设置时跳过 Docker 用例。

[集成测试](services/ai-api/test/temperature-analysis.test.mjs)给 `createAssistantApp` 同时注入 `statistics` 和 `analysisRunner`。可选的 `analysisOptions` 接受 `maxRepairs`（0～3，默认 3）、`maxCalls`（含首次和修复，默认 4）和 `registryPath`（隔离的本机 SQLite 文件，省略时仅在内存登记）。仅用于合成数据，默认关闭。见[日均值复核口径](../docs/ai/sandbox/design.md)和[接口](../docs/ai/sandbox/openapi.yaml)。

## 个人记忆

在本目录执行 `pnpm --filter @nexus/memory-core build` 和 `pnpm --filter @nexus/ai-api build`。回环演示默认注入 `createPersonalMemory()`，仅限单进程。配置独立合成 PostgreSQL 16 的 `ASSISTANT_TEST_DB` 后，执行 `node services/ai-api/test/demo.mjs 3001 memory` 可跨重启保存偏好，重启后会话本身仍为临时存储。仅在专用测试数据库中运行，初始化会创建 `memory` Schema。

宿主可显式装配 `@nexus/memory-core` 导出的 `openPersonalMemory(url)`，先调用 `migrate()` 后作为 `memory` 传入 `createAssistantApp`，结束时调用 `close()`。真实站点默认不启用。自动提取默认关闭。知识库通过 `allowsPreferenceExtraction(sub, assistantId, files)` 明确允许非敏感资料才可产生候选。回环样本仅允许会议记录 v3，其余资料默认拒绝。执行 `node --test --test-isolation=none modules/memory/core/test/*.test.mjs services/ai-api/test/memory.test.mjs` 核验[个人偏好](../docs/ai/memory/design.md)与模型出站，缺数据库时跳过 PostgreSQL 重启与并发用例。

## 从合成反馈复跑发布检查

沿用上面的共享反馈装配。在本目录构建后执行 `node --test services/ai-api/test/feedback.test.mjs`。见[样本与放行规则](../docs/ai/evaluation/design.md)、[管理接口](../docs/ai/assistant/openapi.yaml)和[集成示例](services/ai-api/test/feedback.test.mjs)。

在仅选合成手册 v3 的会话查询 E001 上限并提交反馈。具有诊断和核验权限的管理会话从反馈中取出 Run 与证据标识，独立核对第 3 行后，按以下步骤在管理入口复验。

1. 向 `POST /api/ai-admin/feedback/{feedbackId}/samples` 提交 `{ runId, evidenceId, verified: true, expectedCelsius: 75, origin: 'synthetic-equivalent', expiresAt: Date.now() + 60000, maxAttempts: 2 }` 的 JSON 编码。
2. 向同一反馈下的 `POST /checks` 提交返回的 `revision` 和 `model`，分别选 `fast` 和 `deep`，保存每次的预期、实际与差异。核验权限为 `AiAdmin.Feedback.Review`，还需 `AiAdmin.Access` 与 `AiAdmin.Feedback.Read`。只使用本地隔离合成资料。

## 模型管理与用量核对

构建 Model Core、Assistant Core 和 AI API 后运行 `node --test services/ai-api/test/model-admin.test.mjs`。使用 `node services/ai-api/test/demo.mjs 3001 managed 3002` 同时启动两套合成 BFF，见[管理端步骤](../apps/ai-admin/README.md)和[治理规则](../docs/ai/model/design.md)。

在同一进程以 `createManagedModels()` 创建合成目录，作为 `models` 同时传入 `createAdminApp` 和 `createAssistantApp`，使用目录自带的共享账本。受信宿主可通过 `@nexus/model-core` 的 `createModelReleases(catalog, seed, probe)` 提供部署描述、初始配置和可取消的受控探测端。业务发送端须按目标标识绑定可信客户端。默认宿主不启用模型管理。

## 对照合成版本与独立替换模型

按[样本复跑步骤](#从合成反馈复跑发布检查)建样本。使用同一管理权限向 `POST /api/ai-admin/feedback/comparisons` 提交 `{ samples: [{ feedbackId, revision }], repetitions: 2 }` 的 JSON 编码。保存报告及实际修订，按[对照口径](../docs/ai/evaluation/design.md)查看各轮基线、候选、差值与缺失项。合成价格与用量只用于检查计量。

在本目录安装依赖后运行以下命令。最后一条会在独立输出目录中各编译一个适配器，执行同一组授权、撤权、取消、故障和返回用例。

```sh
pnpm --filter @nexus/evaluation-core build
pnpm --filter @nexus/ai-api build
node --test --test-isolation=none modules/evaluation/core/test/*.test.mjs services/ai-api/test/feedback.test.mjs
pnpm --filter @nexus/model-probe build
pnpm --filter @nexus/model-probe test
```

[最小宿主](services/model-probe/src/index.ts)仅装配 Model。用 `createLocalHost(authorized, send)` 直调本地函数，或以 `createLoopbackHost(authorized, port)` 连接受信的本机合成服务。两者均返回 `ModelSession<{ text: string }>`。回环适配器固定 127.0.0.1，禁止重定向，只接受小型定长响应。服务端和端口由[集成测试](services/model-probe/test/host.test.mjs)提供。仅验证合成场景的适配器替换。

持久读取通过 `createFileReads` 装配。使用发布目录时给 API 和 Worker 传入同一 `models`。独立 Worker 还需配置与 API 相同的 `knowledge` 与 `retrieval` 才能恢复语义检索。执行 `node --test services/ai-api/test/{file-reads,retrieval}.test.mjs`，设置独立的 `ASSISTANT_TEST_DB` 后覆盖持久任务和索引等待。详见[集成评审修正](../docs/ai/assistant/changes/0052-integration-review.md)。

## 指定版本在线委派

[onlineFileReader](packages/file-access/src/online.ts) 供受信助手宿主按当前会话调用。传入 authority、file 两个 HTTPS 根地址、专用签发 credential、sourceRevision、targetRevision 以及配置为 File 受众的 machineToken 函数。每次调用 check、metadata 或 content 时，宿主先验证本次用户、助手、场景及双 ID 选择，再传 userToken 和 selection。禁止直接绑定浏览器或模型输入。返回调用号、链路号及对应值，拒绝时为 null，依赖不可确认时抛出脱敏错误。原始流只交获准处理器，不向浏览器发送。参见 [IAM 在线委派](../docs/iam/authorization/file-qa-online.md)。在本目录运行 `pnpm --filter @nexus/file-access build` 和 `pnpm --filter @nexus/file-access test`。

## Knowledge 独立索引客户端

在本目录构建并测试 `pnpm --filter @nexus/knowledge-core build` 与 `pnpm --filter @nexus/knowledge-core test`。按[隔离联调说明](../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定版索引机器)复验真实服务。

仅在受信索引进程按[机器配置](../docs/file/authorization/index-machine.md)装配 `createIndexReader({ issuer, origin, clientId, secret, maxBytes })`。issuer 是固定 AuthServer HTTPS 源，origin 是独立 File 机器网关 HTTPS 源，maxBytes 是按处理预算指定的本次原文字节上限。返回函数只接收 `{ fileId, versionId }` 与可选取消信号。每次取得 File 受众凭据，分别查询元数据和内容。只有两项均通过才向索引进程返回 ok 及版本信息与字节，denied 和 unavailable 均不返回资料。默认宿主不装配，严禁绑定为用户或任务执行器。

### 代用户任务读取指定版本

[隔离接入](../docs/ai/assistant/file-jobs.md)使用 @nexus/assistant-core、@nexus/file-access 和 @nexus/ai-api。按工作区要求安装后运行 `pnpm --filter @nexus/ai-api build`、`pnpm check:deps`，分别运行三包的 typecheck 和 test。仅将 FILE_JOBS_TEST_URL 指向可丢弃的独立 PostgreSQL 16 空库，执行 `node --test modules/assistant/core/test/file-jobs.test.mjs` 可复验租约、取消与结果复核。真实委派使用 [IAM 专项](../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。

### 隔离来源事件

在本目录执行 `pnpm --filter @nexus/knowledge-core build` 和 `pnpm --filter @nexus/knowledge-core typecheck`。独立的 [RabbitMQ 消费与对账任务](../docs/ai/knowledge/design.md#隔离来源事件消费)默认关闭。消费和对账须各自配置独占执行器凭据，首次和重启先完整核对，启动后按宿主周期重查。使用[联调入口](../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#file-来源事件与增量消费)启动专用数据库及真实 IAM、File，不连接共享消息环境。

### 指定文件问答启动

[可信启动](../docs/ai/assistant/file-launch.md)在 @nexus/assistant-core 使用 PostgreSQL 16 独立绑定，在 @nexus/ai-api 的可选 fileLaunches 装配中调用 IAM 和 File。执行 `pnpm --filter @nexus/ai-api build` 后，以独立空库设置 ASSISTANT_TEST_DB 并运行 `node --test services/ai-api/test/file-launch.test.mjs`。未设置该环境变量时跳过持久绑定测试。

## 指定版文本问答

[隔离装配](../docs/ai/assistant/file-answer.md)通过独立 FileQa 入口处理已就绪 TXT。构建 @nexus/ai-api 后，用 `node --test modules/assistant/core/test/{file-answer,evidence}.test.mjs` 复验本轮证据、数值和原版范围。用 `node --test modules/knowledge/core/test/{text,selected-text}.test.mjs` 复验编号、型号、中文词法和邻段授权。真实 File、SSO 与模型出站请按[浏览器验收](../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定文本版本问答)执行。

[多文件和多版本比较](../docs/ai/assistant/file-answer.md#比较多个文件或版本)沿用同一装配。执行 `node --test services/ai-api/test/selected-comparison.test.mjs` 核对事实顺序、范围、数值差异、缺证和证据重绑。

### 原文摘录

按[计量说明](../docs/ai/assistant/file-answer.md#原文摘录)核对启用范围。构建 @nexus/ai-api 后，设置 FILE_JOBS_TEST_URL 指向一次性隔离 PostgreSQL，在本目录执行 `node --test modules/assistant/core/test/{excerpt,disclosure}.test.mjs`。未设置该变量时只执行单元用例。

### 披露记录生命周期

按[计量与清理](../docs/ai/assistant/file-answer.md#披露记录清理)配置独立受信任务。先执行 `pnpm --filter @nexus/ai-api build`。在可丢弃的隔离环境中将 FILE_JOBS_TEST_URL 与 ASSISTANT_TEST_DB 指向 Assistant 测试 PostgreSQL，将 NEXUS_R2_TEST_URL 指向独立 pgvector 测试库。运行 `node --test modules/assistant/core/test/disclosure*.test.mjs packages/file-access/test/retirement.test.mjs services/ai-api/test/disclosure-rebuild.test.mjs`，以及[真实 IAM 和 File 联调](../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#披露记录生命周期)。索引重建仅验证重建前后计量保持，不为指定版本问答写入索引。

### 指定文本等待

按[后台处理说明](../docs/ai/assistant/file-jobs.md#指定文本等待与恢复)配置。仅在专用临时 PostgreSQL 设置 FILE_JOBS_TEST_URL 与 ASSISTANT_TEST_DB，在已安装 vector 扩展的专用临时 PostgreSQL 设置 FILE_WAIT_VECTOR_TEST_URL。构建 AI API 后执行以下命令。

```sh
node --test --test-concurrency=1 modules/assistant/core/test/file-*.test.mjs modules/knowledge/core/test/processing.test.mjs services/ai-api/test/file-answer-processing.test.mjs services/ai-api/test/file-job-verify.test.mjs
```

未设置相应变量时跳过对应专项。退出后恢复、两人等待与独立取消还须执行[真实服务联调](../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#等待与恢复)。

### 指定版 PDF

隔离助手和 Worker 同时装配 [selectedParser](modules/knowledge/core/src/pages.ts)，仅提取可靠文字与定位。配置、单页授权和回退见[原版单页预览](../docs/ai/assistant/file-answer.md#原版单页预览)。沿用上文解析器测试环境并构建 AI API 后，运行 `node --test --test-concurrency=1 packages/file-access/test/online.test.mjs modules/assistant/core/test/file-answer.test.mjs modules/knowledge/core/test/pages.test.mjs modules/knowledge/core/test/selected-text.test.mjs services/ai-api/test/selected-comparison.test.mjs`。真实链路另见[联调夹具](../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#pdf-问答与单页预览)。
