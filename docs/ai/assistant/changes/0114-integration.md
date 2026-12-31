# 0114 原助手工单的隔离联调与集成评审

## 变更背景

[原始集成](0061-integration.md)留下 7 张工单共 16 项未勾选的条件。[指定文件问答](0099-integration.md)有独立的增量规格和验收记录。[0105](0105-remaining-approval.md)另行批准两组隔离专项。本次将分散在各次验证中的证据对应到原条目，保留各自的样本、服务和基线限制。

## 变更内容与范围

功能验收文档变更。更新[验收表](../tasks.md)、仓库入口及 Assistant、Knowledge 的现行说明。在[原规格](../../../../.scratch/ai-assistant/spec.md)和原工单 17、25 的 Comments 末尾追加证据。记录本轮集成、两份初评和复验结果。

## 不涉及范围

依照[增量规格](../../../../.scratch/ai-file-qa/spec.md#out-of-scope)保留原正文、状态、依赖、勾选及所有历史评论。不修改历史记录、批准正文、ADR、契约、清单、配置或运行时代码。不发布、不授权、不接入企业资料或生产服务。

## 影响分析

本次文档更新不增加入口、访问权或依赖。分别核对指定文件问答、附件站点、统计入口及同步任务的适用场景。原工单条件、增量票、阶段验收和测试运行次数分别统计。文档按 Static Analysis 检查路径、链接、锚点、表格和历史内容。

## 最终实施结果

**原 7 张工单的 16 项条件均有对应的隔离证据。** `ai-assistant-resume-integration` 集成至 `5491f6ed`，分组回归通过 629 个不同用例，零跳过。其中 .NET 204 项（含浏览器 8 项）、Node 373 项、Vue 44 项、Python 8 项。另列部署测试 62 项和 PGlite 重复验证 9 次。附件首轮失败，原构建单独复跑通过，首轮原因未确认。验收限各专项的隔离环境和批准范围。

### 集成范围

从 `ai-file-qa-integration@537d90d9` 建立 `ai-assistant-resume-integration`。[首批指定文件验收](0099-integration.md)中的 25 张增量工单、94 项条件及分段回归的 699 个用例保留原口径。下表仅列本轮变更，提交号为集成分支的提交。

| 范围 | 记录与验证 | 提交 |
| --- | --- | --- |
| 评审及公共依赖 | [评审准备](0102-remaining-review.md)、[A、B 分别获批](0105-remaining-approval.md)、[IAM 逐跳授权](../../../iam/authorization/changes/0170-remaining-iam.md)、[File 实施](../../../file/authorization/changes/0024-remaining-file.md) | `9fc7fa8e`、`a97465b6`、`a4de3a16`、`039e6186` |
| 原 18、20 | [桌面双选及首次兑换过期](0103-18-real-launch.md)、[等待后从同一执行预览 TXT](0104-20-wait-preview.md) | `7c7be7d7`、`374d2261` |
| A · 原 30 | [会话与任务](0107-30-attachments.md)、[页面入口](0108-30-ui.md)、[本人附件联调与入口关闭](0110-30-real.md) | `899966ae`、`e8510fa5`、`a7a21f91` |
| 原 31、32 | [同一产物跨账号撤权](0111-31-warm-revocation.md)、[T16 与 R4 重连](0112-32-r4.md) | `d9fa808b`、`875ec3bf` |
| B · 原 40 | [统计与空正文处理](0106-40-statistics.md)、[冻结清单及统计联调](0109-40-real.md) | `4ba82e85`、`1520c6b5`、`33cb827a`、`b05185fc` |
| 评审与回归修复 | [评审修复](0113-review-fixes.md)、[交付审计与普通遥测隔离](0115-delivery-audit.md) | `37defe4c`、`5491f6ed` |

[原工单证据表](../tasks.md#原工单基线与真实联调条件)按原条目逐项列出 7 张工单的 16 项隔离结果。另列已勾选的 25、29。原 17 的证据来自前次同版联调。本轮不改原 47 张票的 127 / 143 勾选，不据此推断所有条件都做过真实服务联调。

### 验收限制

- 指定文件问答仅覆盖已获准版本。原 18 的桌面预览曾等待引用超时，原 32 的 T16 首次等待 V4 引用超时，原断言下各自复跑通过。R4 独立通过。原 31 的重排通过隔离执行器验证，模型使用受控接收端。完整 T14 混合检索、换代与回退仍须另验，完整 Phase 2 仍为 BLOCKED。
- 按[批准范围](../remaining-review.md)，附件与统计使用独立站点及分别授权的操作，新增操作默认关闭。隔离环境分别发布清单并授权，由网关预判，目标服务复核，直调同样受控。A 仅验证提交人使用同版合成 TXT，B 仅验证两个受控目录的合成 CSV 和固定超温规则。B 属于 T20 专项，不代表完整 Phase 4。两组期限均只适用于本次隔离环境。
- 各票使用记录所列的代码、数据和夹具。下文单列修复后的集成复验，不将各票的通过次数相加。

### 初评处置

[0113](0113-review-fixes.md) 记录修复和定向验证。下列编号对应文末各自的初评，保留两份报告对交付审计的独立判断。

- **Standards**　1～4 统计站点强制 HTTPS，取消和超时传入重排及推理，统计解析移到请求内受限线程，附件回放与重试规则归属 Assistant。5～8 补齐 File 具名契约、数据库分页、集中错误码和测试方法命名。9 同步架构和评审稿的当前状态。10 为两个站点补充交付审计。三项建议分别落实为复用夹具配置函数、按收据键及数据传参、分开表示用途与客户端。
- **Spec**　1 附件任务等待行锁跨过期限时拒绝写入答案。2 File 用建立快照的首条 SQL 取得截止点，首查前发布的新版与快照时间一致。3 站点按固定字段关联主体、操作、调用、决策和结果，核对成功、部分交付和拒绝。

集成回归在 `37defe4c` 发现审计默认写入标准错误流，触发普通遥测白名单检查。[0115](0115-delivery-audit.md) 取消该回退，A、B 均须显式配置独立审计接收端。同步或异步写入失败后，所属站点后续请求返回 503。已发送的响应无法撤回，失败事件也不能计为已存证。隔离站点的临时审计文件随测试目录销毁，未接入生产审计。

### 集成复验

下表各组均通过，零跳过。除单列的 .NET 组外，基线为 `5491f6ed`。浏览器跨服务联调在下节单列。

| 范围 | 通过 | 口径与限制 |
| --- | ---: | --- |
| .NET 架构与授权 | 196 / 196 | `37defe4c` 构建通用架构、IAM 和 File 集成工程，零警告、零错误。通用架构 183、IAM 架构 5、AssistantScopeTests 4、AssistantFileTests 4。至 `5491f6ed` 的 `aspnet-core/` 无变化 |
| Node 工作区 | 373 / 373 | Assistant 51、Knowledge 44、File Access 26、AI API 190、其他包 54、脚本 8。另用 PGlite 复跑检索 9 / 9，未重复计入 |
| Vue | 44 / 44 | 助手 42、AI Admin 2。页面与受控协议回归 |
| Python | 8 / 8 | [页区解析](../../../../fast-api/page-reader/README.md) |
| 部署 | 62 / 62 | [部署计划与门禁](../../../../deploy/README.md)，只读计划列出 514 项、2 个节点、19 步。本轮新增 10 个开发入口和 9 个测试入口，均未绑定服务 |

- [0106](0106-40-statistics.md) 当时缺少数据库、解析进程或 Runner，跳过 44 项。此次在隔离环境运行相同四组文件，File Access、Knowledge、AI API 和脚本合计 268 / 268，已含在 373 项中。测试集有变化，未修改历史计数。
- Node 工作区通过构建、类型和依赖检查。两个 AI 前端通过类型检查和构建。文件启动、披露、助手范围和 IAM 契约四份检查脚本均通过。清单发布、操作启用与角色授权各自独立，本次未向共享环境发布。

### 浏览器跨服务联调

在 `5491f6ed` 使用真实 Chrome、SSO、IAM、File、网关和助手，模型与重排使用受控接收端。在 IAM 集成测试工程中按 `FullyQualifiedName~Gateway.<测试筛选>` 逐组执行。

| 原票与范围 | 测试筛选 | 通过 / 总数 | 通过耗时（分钟） |
| --- | --- | ---: | ---: |
| 18 · 桌面双选、过期与预览 | FilePreviewBrowserTests | 1 / 1 | 4.0027 |
| 20 · 等待后打开同版原文 | FileWaitBrowserTests | 1 / 1 | 6.2157 |
| 30 · A 本人附件（复跑） | AttachmentBrowserTests | 1 / 1 | 11.2124 |
| 30 · 关闭附件的指定文件入口 | FileAnswerBrowserTests | 1 / 1 | 8.4848 |
| 31 · T10 同一解析产物逐项撤权 | FileRevocationBrowserTests | 1 / 1 | 7.8998 |
| 32 · T16 原版 PDF 里程碑 | `FileMilestoneBrowserTests.Original_page_and_answer_` | 1 / 1 | 7.0386 |
| 32 · R4 补充、取消和重连 | `FileMilestoneBrowserTests.Amended_run_recovers_` | 1 / 1 | 5.3826 |
| 40 · B 受控目录统计 | StatisticsBrowserTests | 1 / 1 | 4.9249 |

8 组分别取得 1 项通过记录，零跳过。A 另有一次失败尝试。

- A 首轮耗时 6.8857 分钟，在 Worker 唤醒未完成时断言失败，原因未确认。在相同构建、授权、重试和超时设置下单独复跑。复跑的脱敏步骤记录显示 6 次成功上传、6 次模型调用、6 次成功下载、7 次成功预览。102 次 VerifyTask 均返回 204，6 次 Worker 核验耗时 11.14～16.84 秒。
- A 首轮、B 和关闭附件组的脱敏日志含 `NullReferenceException` 字样。本轮未独立跟踪 CLR 异常，无法据此判断是否实际抛出该异常。[0099](0099-integration.md#验证记录) 的跟踪仅覆盖当时的代表组。
- 原批处理运行期间调整了仓库外的日志脱敏过滤器。工单 20 已写入成功状态及站点前后摘要，批处理末尾出现 EOF 错误，缺少 `end-commit` 记录。未采用批处理的汇总退出码。
- 独立核对各组状态、成功日志、实际通过数与跳过数，运行后 HEAD 为 `5491f6ed`。站点和 Node 产物的汇总摘要与运行前及附件复跑一致，三个 .NET 测试程序集与 `37defe4c` 构建的指纹一致。

### 复验入口

- 按[既有复验命令](0099-integration.md#复验命令)准备 PostgreSQL 16、pgvector、页区解析、开发 Runner、Node.js 24.19.0 与 pnpm 10.33.4。额外将 `PRIVATE_ATTACHMENT_DB` 与 `FILE_JOBS_TEST_URL` 指向同一专用临时库。分别在两个 AI 前端根目录按[应用说明](../../../../apps/README.md)安装和构建，再执行 `node --test --test-concurrency=1 test/*.test.mjs`。
- .NET SDK 10.0.107 采用 `DOTNET_PROCESSOR_COUNT=2` 和 `-m:1` 串行验证。[核心组](0113-review-fixes.md#验证)与[浏览器组](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#选择测试范围)分开运行。附件和统计分别按 [A](0110-30-real.md#复现) 和 [B](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#两个受控目录的超温统计) 准备，启用独立审计接收端。仓库根目录执行 `python3 -m unittest discover -s deploy/tests -v` 与 `./deploy/nexus plan`。

### 文档核对

Static Analysis 核对本次 8 份文档的 285 个仓库链接（含 15 个锚点）、13 张表格列数、目录和 Git 空白。原规格及原 17、25 的既有内容保留，新增文字均在 Comments 末尾。逐票对照 47 张原票的 143 项条件和表内 16 个序号。核对集成提交、批准正文、两份初评原顺序及对应基线的引用路径。

### 两份初评的阅读方式

以下报告保留修复前的判断、编号和行号。文件路径以仓库根目录为起点。评审覆盖至 `d9fa808b` 及原 32 的测试增量。修复与复验见上文。

## Standards

只读检查了 537d90d9 至 d9fa808b 的 129 个变更文件和工单 32 额外 27 行测试。未发现未跟踪文件。以下仅涉及本轮新增代码和文档，未运行测试。

### 规范问题（10 项）

1. **统计服务可在缺少 HTTPS 配置时接收凭据。** `nodejs/services/ai-api/src/statistics.ts:17–25,31–44` 的 `https?` 可省略，接收 Bearer 时也未检查协议。`nodejs/services/ai-api/test/statistics.test.mjs:20–21` 就以此方式启动监听。按 `docs/ai/assistant/statistics.md:9` 和 `docs/ai/assistant/remaining-review.md:14`，真实站点应在缺少证书时拒绝启动或拒绝非 HTTPS 请求。测试可用独立注入入口。现有真实联调夹具已传证书。
2. **附件任务的取消和截止时间未覆盖模型调用。** `nodejs/services/ai-api/src/attachment-worker.ts:35–36,77–87` 建立 50 秒信号，未传入 `answerFile`。后者在 `nodejs/services/ai-api/src/file-answer.ts:129,145` 为重排和推理分别新建 30 秒信号。已发出的请求可能在任务取消或超时后仍继续。按 `nodejs/AGENTS.md:18,24` 应合并父信号和单次调用上限，保留发送后不自动重试的限制。
3. **受控统计在 HTTP 事件循环执行大文件同步解析。** `nodejs/modules/knowledge/core/src/controlled-statistics.ts:51–60` 直接调用使用 `csv-parse/sync` 的 `tableParser.parse`，输入可达 16 MiB。解析期间不能响应断连和截止信号。`nodejs/AGENTS.md:24` 要求隔离 CPU 密集解析。可在同一请求内使用受限解析线程或按块让出事件循环并检查取消，保留 B 组无后台任务、无独立统计身份的边界。
4. **附件业务规则落在宿主。** `nodejs/services/ai-api/src/private-attachments.ts:138–155,194–212` 决定回放所需权限及省略摘录条件，`nodejs/services/ai-api/src/attachment-worker.ts:63–97` 决定任务尝试次数、重试和终态。`nodejs/AGENTS.md:8,17–18` 要求宿主处理协议和装配，用例复核操作与资源。将这些规则移入 assistant-core 用例，注入授权、原版、模型和持久化接口。
5. **File 的应用契约未按用例表达输入和输出。** `aspnet-core/modules/file/src/Nexus.File.Application.Contracts/Assistant/IAssistantFileAppService.cs:7–15` 九个方法只有 CancellationToken，共用 `AssistantFileDto` 的可空 JSON、字节和文件名。普通 Freeze、Page 也靠 `aspnet-core/modules/file/src/Nexus.File.HttpApi/Filters/AssistantParameters.cs` 及原始决策 JSON 传参。`aspnet-core/docs/coding-conventions.md:71–72,102–104` 要求独立输入、由契约负责基础约束，只有含义和可见范围一致时才复用输出。保留一次性授权上下文，至少将普通 JSON 操作的业务参数与响应改为具名契约。
6. **清单分页在内存完成。** `aspnet-core/modules/file/src/Nexus.File.Application/Assistant/StatisticsManifests.cs:69–80,128–135` 每页从数据库取得完整快照，反序列化最多一万项，再用 `all.Skip(offset).Take(size)` 分页。按 `aspnet-core/AGENTS.md §6`，应由仓储在数据库内校验完整冻结集合并按冻结顺序返回所需页面，保留撤权时整份拒绝的语义。
7. **File 业务错误码未集中声明。** `aspnet-core/modules/file/src/Nexus.File.Application.Contracts/Assistant/AssistantFileFailure.cs:7–11` 将所有状态编码为 `Nexus.File:AssistantDenied`，冲突、到期和依赖失败仅用 HTTP 数字区分。按 `aspnet-core/AGENTS.md §5` 和 `aspnet-core/docs/project-structure.md` 的 Domain.Shared 约定，集中声明业务错误码，在 HTTP 层映射为已发布的状态和公开错误。
8. **六个新增异步测试缺少 Async 后缀。** `aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Assistant/AssistantFileTests.cs:23,183,200,230` 和 `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/AssistantScopeTests.cs:28,52`。按 `aspnet-core/AGENTS.md §5` 补齐后缀，同步检查测试筛选器。
9. **当前状态说明与验收记录冲突。** `docs/ai/assistant/remaining-review.md:3` 仍标“真实联调仍为 BLOCKED”，`docs/ai/architecture.md:5,40` 仍称两组待接入。按根 `AGENTS.md §6` 同步当前状态，链接 0109、0110 的隔离结果。保留批准正文和历史记录，明确生产仍关闭。
10. **Assistant 本地处理结果缺少关联审计。** `nodejs/packages/file-access/src/scope.ts:81–98` 校验决策后仅返回主体 ID，`nodejs/services/ai-api/src/statistics.ts:11–14,57–64` 和 `nodejs/services/ai-api/src/private-attachments.ts:19–23,205–220` 未将本地拒绝、最终交付或失败与决策关联。比如 IAM 放行后 Assistant 因会话不属于本人返回 404，IAM 只能记录先前的放行，File 此时还未收到调用。按 `docs/ai/assistant/remaining-review.md:18` 保留请求范围的关联号和决策引用，记录本地结果及适用的版本或清单，排除正文和证明。

### 可选建议（3 项）

- **可能的 Duplicated Code**。`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/AiBrowserFixture.Attachment.cs:53–63` 和 `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Fixtures/AiBrowserFixture.Statistics.cs:96–106` 的 `string Executor(...)` 都生成随机凭据、写入摘要、应用和操作清单。可在共用夹具提取配置函数，保留各组独立取值。
- **可能的 Data Clumps**。`aspnet-core/modules/file/src/Nexus.File.Domain/Assistant/Repositories/IAssistantFileRepository.cs:5–7` 和 EF 仓储实现反复传 `Guid tenant, Guid actor, string kind, Guid requestId`，新增方法另有八个参数。可为收据键及写入内容分别定义类型，减少同类型参数错位。
- **可能的 Primitive Obsession**。`aspnet-core/modules/file/src/Nexus.File.Application/Assistant/AssistantAccess.cs:49–83` 以 `$"{role}/{scope}/{purpose}"` 和 `$"client/{serviceRole}/{Client}"` 将两种不同授权关系装在一个字符串集合中。可用两类具名值表示，并仅在读写既有快照时转换。

共 13 项，其中规范问题 10 项、判断性建议 3 项。优先处理统计站点的 HTTPS 要求和任务取消传递。

## Spec

对比 `537d90d9` 到 `d9fa808b` 的 129 个文件，无未跟踪文件。另看了工单 32 工作树相对 `a7a21f91` 的 27 行里程碑测试增量。按 `docs/ai/assistant/changes/0105-remaining-approval.md:9–16` 采用两组获批边界。以下「评审稿」指 `docs/ai/assistant/remaining-review.md`。

1. **高 · 工单 30 到期时仍可写回答案。** 评审稿第 37 行要求「到点即停读、停发，历史、引用、回放及派生内容同步隐藏，禁止在途写回」。`nodejs/modules/assistant/core/src/attachments.ts:165–172,187–191` 在构造 UPDATE 前读取时钟，`finish` 自动提交后才再次执行 `fresh`。若更新等待行锁时跨过到期点，调用方收到失败，数据库仍已保存 completed 和答案，直到补扫。建议在事务内先锁定任务，核对实际期限、租约和状态，过期时回滚。补测锁等待跨越到期点后实际未持久化答案。
2. **中 · 工单 40 截止时间早于冻结快照。** `.scratch/ai-assistant/issues/40-stable-manifest.md:18` 要求「按截止点生成稳定版本清单」，评审稿第 58 行要求「在同一快照固定截止点」。`aspnet-core/modules/file/src/Nexus.File.Application/Assistant/StatisticsManifests.cs:36–54` 在第一条数据库查询前读取应用时钟。`aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Repositories/Assistant/EfCoreAssistantFileRepository.cs:17–25,57–70` 随后才获取连接、建立可重复读快照并读取当前版。等待连接期间提交的 V2 可能进入一个标示为 V2 发布前的清单。建议由建立快照的首条 SQL 同时取得截止时间，并补测冻结开始至首个查询之间换版。
3. **中 · A、B 的 Assistant 交付审计缺少关联。** 评审稿第 18 行要求「审计关联主体、操作、调用号、决策、版本或清单、结果」。`nodejs/packages/file-access/src/scope.ts:81–97,120–158` 核验决策号、调用号后仅传回主体或业务数据。`nodejs/services/ai-api/src/private-attachments.ts:205–223` 和 `nodejs/services/ai-api/src/statistics.ts:53–65` 未留下关联最终交付结果的站点审计。现有 IAM 和 File 记录可确认两跳授权，却无法区分最后一次 File Check 成功后助手完整交付、部分交付或本地失败。建议传递脱敏关联信息并核对成功、部分结果与拒绝记录，排除正文及凭据。

**范围和限制**　工单 18、20、31、32 的补验增量与各自验收目标一致，未见额外扩展。按 `.scratch/ai-file-qa/spec.md:201,205–209`，历史勾选、依赖及独立专项保持原状。本次仅做静态审查，未重跑测试，未判断工单 32 最终汇总。隔离服务、合成资料和受控模型证据仅适用于批准范围，不能据此确认生产或整个阶段通过。

**初评合计**　Standards 13 项（10 项规范问题、3 项判断性建议），优先处理统计站点 HTTPS 和任务取消传递。Spec 3 项，首要问题是附件到期后仍可能写回答案。
