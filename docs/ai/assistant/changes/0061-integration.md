# 0061 合入统一授权后的 AI 助手集成验收

## 变更背景

[上一轮汇总](0054-integration.md)后，集成分支通过 `aa62be91` 合入主线 `614142da`。IAM 相关工单已在隔离环境验收，AI 侧新增个人会话、管理站点与文件访问客户端的授权验证。需区分已有证据和仍缺的 File 契约。

## 变更内容与范围

本次为功能验收文档变更。汇总 [0055](0055-10-sso.md) 至 [0060](0060-t06.md) 的复验、两份静态评审及逐项修正。更新[阶段验收](../tasks.md)、[规格备注](../../../../.scratch/ai-assistant/spec.md)、[架构](../../architecture.md)与[术语](../../GLOSSARY.md)中的现状及本地 IAM 引用。

## 不涉及范围

不修改代码、测试、清单、配置、部署、契约、ADR、历史变更、工单状态与勾选或既有讨论。不接入企业资料，不开通生产权限。

## 影响分析

无运行时影响或新增依赖。区分工单勾选、场景覆盖和测试执行次数。核对主线祖先、工单统计、文档目录、本地链接及 Git 空白。外部条件缺失的验收保持 BLOCKED。

## 最终实施结果

2026-12-26 · 集成至 `a1bce44f`。47 张[工单](../../../../.scratch/ai-assistant/issues/)中 40 张全勾选，合计 127 / 143 项。[个人登录](0055-10-sso.md)与[管理站点只读目录](0058-33-sso.md)补齐 AI 工单 10、33。真实资料未开放，T10 与正式 T16 仍为 **BLOCKED**。

### 授权与未满足的条件

- IAM 31、33、34、42、43 已在隔离环境验收。[Node 与 IAM 互操作](0056-17-iam.md)验证机器令牌、单记录报告委派、目标复核、任务发起关系和撤权。检索范围使用合成索引，File 站点在 Testing 按指定文件 ID 验证。真实 File 已验证机器直调同一版本被拒、站点缺少资源提供者或执行器时停止交付，尚缺三种身份获准访问同版的证据。
- [剩余 7 张工单的 16 项条件](../tasks.md#尚待真实联调的条件)中，17 缺 AI 用途登记和 File 对委派用户、索引机器及代用户任务的逐版本授权与读取。18 缺可信的短期启动上下文。20 等待同版原文、31 逐环节撤权和 32 正式里程碑依赖相关链路。30 缺受控私有附件生命周期，40 缺按授权与截止点冻结的稳定清单。25 的合成消费端已勾选，真实 T12 仍缺可靠增量通知与权威对账。
- [T06 复验范围](../tasks.md#t06-个人会话复验范围)单列。[Personal](../sso.md) 首发五个操作和 [History](0060-t06.md) 测试九个操作分别发布到独立测试库。真实 SSO 已验证双标签、搜索、管理、分支、临时会话、无证据时拒绝重生成及重新分析。任务列表可返回原等待项，未执行后台任务。工单 29 成功复用原证据仍限[合成验证](0033-29-regeneration.md)，真实 SSO 缺获准的资料或工具来源。

### 复验结果

| 基线 | 验证范围与结果 |
| --- | --- |
| `efe66a10` | [隔离全量回归](../tasks.md#隔离全量回归) 23 组 326 次全部通过，零跳过。Python 19、独立检索 5、Node.js 274（组件 101、API 163、替换宿主 2、脚本 8）、独立 PostgreSQL 复验 9、Chrome 19（管理 2、助手 17）。共 317 个不同用例，另 9 次为 PGlite 与 PostgreSQL 双后端复验。前后端构建、类型与依赖检查通过 |
| `79c6b770` | 真实 IAM 隔离联调中，[0056](0056-17-iam.md) 的 9 项、IAM 架构及任务与审计 8 项、个人登录均通过。AI Admin 在 OIDC 发现请求超时，未计为通过 |
| [0059 修正后](0059-review.md) | Node 定向 37 项、.NET 专项 10 项均通过。后者含个人与管理站点 Chrome、3 项 Node 互操作及 5 项 IAM 架构检查 |
| `373e8181` 与 `a1bce44f` | 新增 History 隔离场景后两提交的 Git 树一致。先行验证首次创建会话返回 503，后续未复现，原因未确认。最终核对 PDB 源文件与构建产物后以 `--no-build` 串行复验，个人、管理与历史 3 项 Chrome 和 5 项 IAM 架构检查均通过，零跳过。ABP 测试模块的 `[DependsOn]` 链提示未影响结果 |

各轮覆盖有重叠，真实 IAM 专项单列，不与合成回归相加。合成回归后仅新增测试、测试登记和说明。没有重复执行全套合成回归。

### 集成检查

- `a1bce44f` 的[部署盘点](0057-inventory.md)通过。`./deploy/nexus plan` 共 443 项登记，218 个 AI 入口未绑定服务，执行顺序 19 项。`python3 -m unittest discover -s deploy/tests -v` 62 项通过，零跳过。`sh -n deploy/nexus`、`python3 -m compileall -q deploy` 和 `uvx --offline mypy deploy`（25 份源文件）通过。未实施部署。
- 在 `a1bce44f` 的 `aspnet-core/` 下执行 `unset Audit__RetentionDays`，随后运行 `DOTNET_PROCESSOR_COUNT=2 dotnet test test/Nexus.Architecture.Tests -m:1 -p:NuGetAudit=false`。.NET 架构测试 183 项通过，零失败、零跳过。
- 确认 `main` 为集成提交祖先。核对本次 5 份 Markdown 的 108 条本地链接及锚点、变更目录与连续编号、47 张工单的勾选统计、两份评审原文和 23 组回归日志。Bash 示例语法和 Git 空白检查通过。

### 评审范围

下列两份报告均针对修正前的 `aa62be91..79c6b770`，保留原路径、行号和判断。每份报告末尾另列对应修正。外部条件单列，不计入评审发现。

## Standards

静态审查 `aa62be91..79c6b770` 的 55 个文件，未发现未跟踪文件。未运行测试。

### 明确违反规范

1. **高 · 个人会话只在页面限制了消息用途。** `apps/ai-assistant/src/App.vue:396,438,447` 隐藏资料选择、编辑和重新分析，但 `nodejs/services/ai-api/src/session.ts:100` 将该 POST 的全部请求统一映射为 `Personal.Ask`。`docs/ai/assistant/sso.md:3,9,16,19` 只登记个人发问，明确不含文件来源。现有 `nodejs/modules/assistant/core/src/index.ts:247–300` 对本人会话仍接受 `editMessageId`、`intent=reanalyze` 和 `scope.mode=selectedOnly`，`nodejs/services/ai-api/src/chat-model.ts:263–289` 可据此装配样本读取工具。影响限于隔离合成数据。依据 `AGENTS.md` §5「入口与清单」「数据与展示」，未接入操作应关闭，前端不能代替服务端。应在 IAM 装配下限制普通提问的字段和范围，补充网关及服务直调拒绝且不创建 Run 的断言。
2. **中 · 授权成功响应接受未声明字段。** `nodejs/services/ai-api/src/session.ts:80–87` 和 `aspnet-core/framework/src/Nexus.Bff/Middleware/GatewayAuthorizationMiddleware.cs:178–184` 检查空计划和 `previews`，其他未知属性会被忽略，工厂决策专用的 `organization`、`sourceDevice` 也会被接受。`docs/iam/authorization/openapi.yaml:515–528` 的 `Decision` 明确 `additionalProperties: false`，`docs/iam/authorization/integration.md:28` 要求拒绝未协商能力。建议对 AI 用户决策限定允许字段，补充异常响应测试。
3. **中 · IAM 响应未限制字节数。** `nodejs/services/ai-api/src/session.ts:77` 对所有状态直接 `await response.json()`，五秒超时无法限制短时间返回的大响应。`nodejs/AGENTS.md:24` 要求在 HTTP 边界校验大小。建议对会话和决策使用有字节上限的读取方法，对分块超限响应也停止读取并拒绝请求。
4. **低 · 新增异步测试缺少 `Async` 后缀。** `aspnet-core/AGENTS.md:74` 和 `aspnet-core/docs/coding-conventions.md:44` 明确要求该后缀。涉及 `aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/` 下 `Gateway/AiAdminSsoTests.cs:13`、`Gateway/AssistantSsoTests.cs:14`、`Gateway/FileMigrationTests.cs:204`、`Machines/DelegatedCallTests.cs:47`、`Tasks/TaskIdentityTests.cs:23`。相邻存量用例也常省略，但未见测试例外条款。

### 维护性判断

5. **可能的 Repeated Switches。** `aspnet-core/framework/src/Nexus.Bff/Endpoints/BffEndpoints.cs:64` 的 `code is "Assistant" or "AiAdmin"` 和 `Middleware/GatewayAuthorizationMiddleware.cs:142,183` 的 `!machine && application is ("Assistant" or "AiAdmin")` 重复定义适用站点，新增站点时易遗漏版本或响应检查。可在中间件装配时传入这一组检查所需的配置。
6. **可能的 Data Clumps。** `nodejs/services/ai-api/src/assistant.ts:35–36` 和 `admin.ts:40–42` 都传递 `token, request.method, request.routeOptions.url, request.headers['x-nexus-operation']`。`session.ts:4` 还将路由字段设为可选。可让两个 Guard 共用一个提取函数和具名请求类型，避免漏传或错位。

### Standards 对应修正

[0059](0059-review.md) 按上述编号处理。

1. Personal 仅允许普通提问和自动范围，不装配检索或工具。网关与直调复验未开放的请求均被拒，未增加 Run。
2. 两站点的网关与服务仅接受八个必填字段和空计划。多余字段返回 503，网关未转发。
3. Node 按实际字节限制 IAM 响应，超过 65,536 字节停止读取。已覆盖分块超限。
4. 五个新增异步测试补齐 `Async` 后缀。
5. 适用站点统一在 BFF 装配时决定，中间件接收修订配置键。
6. 两个 Guard 复用 `bindSession` 和 `SessionRequest`，统一取得实际路由和操作。

## Spec

仅审查 `aa62be91..79c6b770`。核对 `git diff --merge-base aa62be91`、`git log aa62be91..HEAD --oneline` 与未跟踪文件清单，10 个提交，未发现未跟踪文件。仅静态审查，未执行测试。以下规格和工单均位于 `.scratch/ai-assistant/`。

1. **P2 · 实现范围与声明不符。** 工单 10 第 8 行「SSO 登录，发问并收到流式回答」，规格第 157 行「仅在已授权的范围内使用模型和工具」。`docs/ai/assistant/sso.md:19` 明确个人会话「不得据此开放资料、检索」。`apps/ai-assistant/src/App.vue:396` 隐藏了资料选择，但 `nodejs/services/ai-api/src/session.ts:92–102` 只按路由核对 Personal.Ask，`assistant.ts:159–164` 原样传递消息。`nodejs/modules/assistant/core/src/index.ts:62–77,248–273,627–629` 接受直接提交的 selectedOnly 合成资料，默认宿主的 `chat-model.ts:171–173,263–291` 可装配手册或选定资料工具。影响限于合成样本，未发现真实 File 外泄。建议在个人站点入口限定准许的提交范围，对未开放范围增加拒绝且不创建 Run 的测试，保留演示环境。
2. **P2 · T06 部分覆盖。** 规格第 216 行「经 SSO 以两人和双标签页操作会话，核对搜索、会话管理、分支祖先、重生成和重新分析、临时会话与任务返回」，工单 10 第 17 行「两标签页重试同一请求只得到一个 Run，异参复用或同会话独立并发请求返回冲突」。`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/AssistantSsoTests.cs:18–55` 验证两个用户、单次提交和刷新，但没有同一登录下第二标签页的重试。双标签证据来自合成 BFF。建议增加 SSO 下的同参、异参断言。第 25–29 行还确认该站点关闭任务与历史管理，完整 T06 需与工单 10 的首项 SSO 验收分列。这个缺口不依赖 File 合同。

**额外范围。** 未发现独立的无关扩展。部署登记解决主线盘点失败，任务与 HTTP 审计标签修正有拒绝结果验证依据。工单 33 第 16 行「管理员单独登录 AI Admin，普通助手用户访问页面或直接请求管理操作均被拒绝」有真实登录及目录拒绝证据，未因此放开管理发布。

**外部 BLOCKED，单列不计缺陷。** 工单 17 第 18 行「以用户委派、机器索引、代表用户的任务身份调用相同版本」仍需 File 逐版本授权。主线站点的指定文件 ID 范围、单记录报告委派与任务准入不能替代该契约，见 `docs/iam/authorization/file-migration.md`、`docs/file/authorization/changes/0002-defer.md` 和变更 0056。工单 18、25、30、40 第 12 行分别要求「短期启动上下文契约」「含来源修订的可靠增量通知以及可对账的权威状态」「受控业务附件的创建、读取、下载及生命周期契约」「按授权和截止点冻结文件版本集合的稳定清单」。未发现对应的 File 公开接口。工单 20、31、32 的真实文件等待、撤权链路与正式里程碑仍依赖其中相应前置条件。工单 25 已勾选部分仅覆盖合成环境。

### Spec 对应修正

1. [0059](0059-review.md) 在服务端限制 Personal.Ask，拒绝选择资料、编辑、重新生成、重新分析与技能。合成演示独立装配。
2. [0059](0059-review.md) 补齐真实 SSO 双标签同参返回原 Run、异参返回 409。[0060](0060-t06.md) 补齐独立历史与分支专项。完整 T06 仍缺真实 SSO 下成功复用原证据的验证。

**Standards 共 6 项**（明确违反规范 4 项、维护性判断 2 项），最重要的是个人提问接受未登记用途，已修正。**Spec 共 2 项**，最重要的是个人会话超出授权范围，已修正。T06 部分覆盖，外部 File 条件另列。
