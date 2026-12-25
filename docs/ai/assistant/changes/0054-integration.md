# 0054 企业 AI 助手集成与验收汇总

## 变更背景

[开发规格](../../../../.scratch/ai-assistant/spec.md)的 47 张实施工单已合入本地分支 `ai-assistant-integration`。评审基线为 `f6504c4`，修正后的工程验证基线为 `26215f2`。仓库入口仍侧重最小宿主，读者难以区分可以本地复验的行为和依赖外部服务的正式验收。

## 变更内容

汇总工单验收与阻塞，记录评审原文、修复和全量回归结果，提供跨栈复验步骤，更新各入口的工程状态。

## 变更范围

仅涉及仓库、Node.js、前端的说明与现状描述，AI 架构、会话领域模型、阶段验收文档、规格实施备注与本记录。

## 不涉及范围

不改代码、测试、配置、契约、历史变更、ADR 或工单验收勾选。不改 IAM、File，不接入企业资料、真实模型或生产 Runner，不发布或推送分支。

## 影响分析

无新增依赖或运行时影响。合成场景覆盖两个应用及本地宿主的交互。真实身份、跨服务授权、资源范围与生产隔离仍有独立前提。保留未勾选项及外部联调状态，避免把自动化测试次数等同于已放行的验收条件。

## 最终实施结果

2026-12-26 · 工程基线 `26215f2`。已按计划更新入口、[工单验收与复现步骤](../tasks.md)和[规格实施备注](../../../../.scratch/ai-assistant/spec.md)。保留全部工单的原始分类、依赖、证据和勾选状态。47 张工单中有 38 张全部勾选。9 张还有 18 项未勾选，共 125 / 143 项已勾选。工单 25 的 3 项仅覆盖合成环境，真实来源修订通知和对账仍受阻。

真实 T10 和正式 T16 仍为 **BLOCKED**。核对 `iam-authorization-integration` 的 `401a9af` 与对应独立工单分支后，IAM 33（`84c5b18`）已验证受控的单记录报告附件委派，43（`aa793b2`）已在 Testing 演练明确文件 ID 的读取与下载，42 的检索范围验收在该基线仍未勾选。AI 侧尚需接通完整的指定版本授权链，不能据此开启私有附件、企业资料或全量统计。

### 集成回归

| 工程提交 | 测试执行结果 | 结论 |
| --- | --- | --- |
| `f6504c4` | 304 次通过，零跳过 | 47 张工单首次集成。评审仍发现用例缺口 |
| `3202f41` | 317 次通过，1 次失败，零跳过 | 合入[评审修正](0052-integration-review.md)后，助手 Chrome 在补充后等待第三问超时。合并问题与补充导致受控模型再次等待 |
| `26215f2` | 319 次通过，零失败，零跳过 | 合入[排队追问修正](0053-controls-regression.md)，保留消息边界并新增 HTTP 回归。原 Chrome 断言、等待时间和受控模型均保留 |

最终执行包括 Python 19、独立检索实验 5、Node.js 工作区 267、独立 PostgreSQL 检索 9 和 Chrome 19。按测试用例计为 310 项，另外 9 次复验相同检索场景。前后端构建、类型检查、包依赖约束和遥测静态检查通过。按包串行执行，采用临时 PostgreSQL 16.14、pgvector 0.8.2、PGlite、Python 3.13.15、开发 Docker、Node.js 24.19.0 和 pnpm 10.33.4。数据库已回收。仅有隔离样本与本地模型，未验证生产数据或外部系统。

本次文档静态检查通过。核对本次 12 份文档的 217 个本地链接，以及相对 `5448426` 的 144 份 Markdown 中全部 1,038 个本地链接。另核对 6 份 YAML 的 159 处引用、两张图源、变更记录编号、工单与验收统计、两份评审原文、Bash 示例语法和空白字符。工程复验在本次纯文档提交前完成。

### 评审原文说明

以下 Standards 与 Spec 两份报告均针对**修正前**的 `f6504c4`，保留原始路径、行号和判断。逐项处理见 [0052](0052-integration-review.md)，补充回归修正见 [0053](0053-controls-regression.md)。

## Standards

审查范围为 `569b4f3` 至 `f6504c4` 的合并基点差异，共 156 个提交、411 个文件，另有 0 个未跟踪文件。以下为静态审查，未运行构建或测试。路径中的 `api/` 代表 `nodejs/services/ai-api/src/`。

### 明确违反规范

1. **高 · 普通目录工具的结果在撤权后仍可送入模型。** `api/catalog-tools.ts:10–15` 只返回 `.discover`，`nodejs/modules/tool/core/src/catalog.ts:130–156` 在工具调用前检查资源。即使下一轮发现时已移除工具，`nodejs/packages/agent-runtime/src/agent.ts:57–61,94–100` 仍保留结果。自动范围、无技能时，`api/chat-model.ts:194–211` 没有复核普通目录工具的具体资源。若读取 E001 后、下一次模型发送前撤销该设备，旧读数仍进入请求。现有合成测试 `nodejs/services/ai-api/test/http-tools.test.mjs:127–131` 可验证此传递路径。按 `docs/ai/architecture.md:41`，工具调用与模型发送各自检查当前权限。建议保存每次结果的授权范围，在实际发送和重试前复核，并增加中途撤权断言。
2. **高 · 模型预留额度低于允许的输入输出合计。** `api/chat-model.ts:118–127,143–147,181,226,293` 以 UTF-8 字节计量，预留 32,000，深度模型输入可占 29,952，只留 2,048 字节给输出。带依据的回答允许 8,192 个字符。合成模型会复制原摘录，单条 1,024 字的中文摘录就可超过 3,000 字节。接近上限时会先通过额度检查再超支。按 `docs/ai/model/design.md:32`，宿主须保证输入加最大输出不超过预留。应统一计量单位，在发送前按实际输入和可执行的最大输出做预留。
3. **中 · 文件续答未在模型边界限制大小。** `api/file-reads.ts:113–116` 只检查 `typeof response !== 'string'`。任意长度的文本会先经 `nodejs/packages/agent-runtime/src/agent.ts:105–110` 包装并传入 Pi，才到 `nodejs/modules/assistant/core/src/evidence.ts:210–212` 的 `verify` 做 8,192 字符限制。按 `nodejs/AGENTS.md:24`，模型输出边界须校验类型、大小与取值。应在适配器返回前拒绝超限输出。
4. **中 · 宿主和 Controller 持有业务规则。** `api/assistant.ts:186–197` 的 `/^(E\d{3}) 上限为 (\d{1,4})℃。$/` 决定哪些手册事实可以进入评测，`api/admin.ts:80–90` 计算技能可绑定的助手和工具，`api/chat-model.ts:275–315` 决定重新分析可用工具、轮次上限和个人偏好优先级。按 `nodejs/AGENTS.md:8,17–18`，宿主负责装配，Controller 接参、调同一用例并映射响应。建议把判定分别移入 Evaluation、Skill 和 Assistant 用例，宿主注入跨模块查询端口。
5. **中 · 合成探针没有并发和截止时间约束。** 启用 `setup` 时，`api/index.ts:35–41,55–64` 和 `nodejs/modules/probe/core/src/runs.ts:48–55,60–69,87–109` 会为每个新提交启动执行，追问队列无上限，等待只响应手动取消。挂起的端口会令执行长期占用资源。按 `nodejs/AGENTS.md:24` 应限制并发、队列和执行时间，超时时取消端口并结束当前执行。
6. **中 · 技能页重试可让旧响应覆盖新状态。** `apps/ai-admin/src/views/skills/index.vue:46–56,95–98,111–113` 的重试按钮始终可按，`load` 不检查在途请求，结束时直接写入目录并调用 `edit` 重置输入。两次重试逆序返回会覆盖新草稿，也可能在退出时重新展示目录。按 `apps/AGENTS.md:9`，页面要处理请求乱序。建议在加载和退出期间禁止重试，丢弃过期响应。
7. **中 · Vben 编辑页未隔离底层表单。** `apps/ai-admin/src/views/assistants/index.vue:14–24,125–141`、`models/index.vue:89–153`、`skills/index.vue:14–22,127–140` 在列表页直接维护字段、校验和控件。`apps/ai-admin/README.md:38,54,66` 已说明私有 Vben 子集未提供表单钩子，但 `apps/AGENTS.md:8,10` 要求例外实现隔离到独立组件，字段和校验放同级配置。可沿用 `tools/HttpImport.vue` 的独立组件做法，保留本应用的 Ant Design Vue 控件。

### 可维护性判断

1. **可能的 Duplicated Code。** `nodejs/modules/knowledge/core/src/{text.ts:21–23,pages.ts:68–69,structured.ts:201–202}` 重复 `codes?.length !== 1`、`/上限|阈值|限值/` 和纯编号判断。提取共同的问题解析函数，保留各格式独立的来源定位。
2. **可能的 Repeated Switches。** `api/admin.ts:61–65,91–95,124–128,179–184` 重复 `if (error.status === 400) throw new BadRequestException()` 及 403、409 映射。建议用针对已知业务错误的 Nest 异常过滤器统一映射，保留各自的兜底状态。
3. **可能的 Data Clumps。** `api/chat-model.ts:149` 接收六个位置参数，`api/regression.ts:47` 已出现 `chatExecutor(ledger, undefined, undefined, undefined, undefined, models)`。建议用具名选项对象，让生产装配和评测都明确所用依赖。
4. **可能的 Primitive Obsession。** `nodejs/modules/assistant/core/src/query.ts:9–28` 以展示文案作为控制键，`api/chat-model.ts:289,294,316–317` 调用 `progress.stop('已达到模型轮次上限')`。建议改为传稳定的 `StopReason`，在展示时映射文案。
5. **可能的 Divergent Change。** `nodejs/modules/assistant/core/src/index.ts:150,209,338,503,638` 的同一闭包同时维护 `verifyKnowledge`、`refreshTasks`、`submit`、`library` 和 `observe`。建议先把来源授权复核和持久任务恢复分别提为模块内函数，保留现有公开用例入口。

共 7 项明确违规、5 项判断。优先处理目录工具结果在模型出站前缺少资源复核的问题。

## Spec

审查 `569b4f3…f6504c4`，共 156 次提交、411 个变更文件，无未跟踪文件。核对 `.scratch/ai-assistant/spec.md` 和 47 张工单的验收条件。下文行号引用该规格，路径相对集成工作树。第 1 项已用 Node 24.19.0 和内存合成样本复现，其他项来自代码和测试断言的静态检查，未重跑全套测试。

### 实现有误

1. **P1 管理员能取得无权文件的名称和版本。** L191「管理权限不包含任意用户的资料访问权。」`nodejs/modules/knowledge/core/src/membership.ts:94–100` 只检查两项管理权限，`nodejs/services/ai-api/src/admin.ts:170–174` 原样返回全部成员。用同一主体把 `allowsBase`、`allowsVersion` 均设为 false，`resolve` 拒绝，`members` 仍返回合成文件名、ID 和版本。应独立校验管理对象范围与元数据读取资格，权限不明时隐藏受限记录。工单 24、31。

2. **P1 文件续答绕过模型发布、停用和共享计量。** L170「执行绑定配置修订」，L171「按部署、资源池、用户和 Run 管理并发及预算。」`nodejs/services/ai-api/src/file-reads.ts:27,97–113` 自建账本，所有选择都映射到固定的 `sample-fast`。即使指定 `sample-pro`，等待期间停用部署也不触发已发布配置校验。反馈从 `assistant.ts:180` 的另一份账本查不到这次尝试。应把模型绑定存入检查点，恢复时复核停用状态并共用计量。工单 08、16、20、37。

3. **P1 持久任务已取消后仍能发出新的模型请求。** L164「取消传递至模型和工具」。`nodejs/modules/assistant/core/src/tasks.ts:157–179,221–233` 只增加数据库修订，Worker 的信号只受 25 秒超时控制。在 `nodejs/services/ai-api/src/file-reads.ts:87` 异步取完解析结果前取消，旧 Worker 仍可通过身份检查并于 L113 发送，后续才因修订不符而写入失败。应在出站前核验有效租约与任务状态，向在途调用传播取消，同时保留其他用户的共享解析。工单 04、13、14、20。

4. **P1 手册对照路径忽略设备工具紧急停用。** L93「紧急停用工具后阻止后续调用」。`nodejs/services/ai-api/src/measurement.ts:8–19` 每次重新建目录并授予 `device_query` v1。只要合成设备授权仍有效，管理端停用该工具后，知识库中的 E001 实测对照仍会执行。应从同一发布目录发现和执行工具，保留设备范围复核，增加停用后对照路径零调用测试。工单 28、34。

5. **P1 立即补充变更故障编号后仍可能发布原编号结果。** L164「立即补充在安全边界生效，根据变化使旧结果失效。」`nodejs/modules/assistant/core/src/run.ts:202–207` 只清空已展示内容。`nodejs/services/ai-api/src/chat-model.ts:155–175,253,332–339` 继续保留旧摘要、证据及原始提问，`retrieval.ts:53` 也始终使用原问题。查询 E001 期间改为 E002，原调用晚到的摘要仍可在结尾发布。应按补充后的条件重新规划，丢弃不适用的结果与证据，断言最终快照和 SSE 都没有旧结论。工单 13、15、19、26。

6. **P2 从“我的任务”可能进入无关分支。** L28「使用同一会话并返回原消息」。`apps/ai-assistant/src/TaskList.vue:57` 传任务 Run ID，`App.vue:235–237` 和 `branches.ts:7–14` 只在叶节点中找。任务已有追问且另一个分支更新时，旧任务链接会落到最后一个分支。应按目标 Run 选择包含它的路径并定位原消息。工单 12、14。

### 缺失或部分实现

7. **P1 已发布 Local 和 HTTP 查询结果到不了用户。** L16「直接向设备服务取得数据和判定依据。」`nodejs/services/ai-api/src/catalog-tools.ts:10–15` 仅返回工具发现函数，没有记录已验证摘要或证据。`chat-model.ts:225–229,332–339` 在此路径只允许固定闲聊文案。`test/http-tools.test.mjs:96–130` 查询 E001 得到 73，却让模型回答会议建议，仅断言 Completed 和模型收到的投影。应将受控结果及覆盖范围转成可核验段落，并断言用户最终看到的数字和来源。工单 15、34、35。

8. **P2 语义检索没有等待索引的路径。** L183「读取等待解析，语义检索等待索引」。`nodejs/modules/assistant/core/src/index.ts:383–384` 对普通知识库查询跳过任务计划。`nodejs/modules/knowledge/core/src/rotation.ts:111–126` 在索引未就绪或未追平时抛错，无法登记等待或恢复。应明确区分待索引、检索故障和无结果，索引就绪后按原 Run 续答。工单 14、26、27。

9. **P2 持久文件追问丢失分支上下文。** L161「追问只读取当前祖先」。`nodejs/modules/assistant/core/src/index.ts:408–424` 持久任务在生成历史前返回，仅保存父 ID。`nodejs/services/ai-api/src/file-reads.ts:85,119–122` 查找和续答只用本次问题及补充。首问 E001 后追问“它的阈值呢”，`nodejs/modules/knowledge/core/src/text.ts:18–22` 收不到编号，直接无匹配。应恢复时重新授权并按当前分支和范围构建上下文，覆盖重启后的指代追问。工单 12、20、32。

10. **P2 界面没有显式查询最新版的入口。** L241「再单独询问最新版本，等待 V4 就绪后使用 V4。」`apps/ai-assistant/src/App.vue:22–34,289–295,377–390` 只能选库或沿原范围重新分析，无法发起带 `latestFileId` 的新查询。`apps/ai-assistant/test/tasks.test.mjs:331–336` 直接构造 HTTP 请求。工单 25 已披露仅做 API，T16 用户路径仍缺这一步。应提供单独选择最新版本的操作，保留原 V3 范围，浏览器验证 V4 等待与交付。工单 25、32。

### 范围与阻塞

未发现明确超出 L248–254 所列范围的行为。按 L259「真实资料必须先通过 T10」和 L261「原型和未接通 IAM 的开发环境仅使用隔离合成资料」，真实 SSO、IAM 委派、File Admin 启动、版本授权与下载、私有附件正向接入、稳定清单仍属已披露的外部 BLOCKED。关闭附件入口符合要求。T10、正式 T16 不能用隔离测试放行。以上 10 项均可在受控样本或现有界面中独立处理。

共 10 项，6 项 P1、4 项 P2。最严重的是管理端未复核资源权限便返回受限文件元数据。
