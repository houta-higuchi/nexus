# 0099 指定文件问答集成验收与评审

## 变更背景

[上轮集成](0061-integration.md)缺少三类身份获准读取同一版本和真实文件问答的证据。本轮从 `ai-assistant-integration` 的 `c1aaacbc` 出发，按 `dd2ecab5` 收录的[增量规格](../../../../.scratch/ai-file-qa/spec.md)和 [25 张工单](../../../../.scratch/ai-file-qa/issues/)核对独立验收条件。

## 变更内容与范围

本次为功能验收文档变更。记录 `ai-file-qa-integration` 的审批、合并、首批指定版本问答及独立来源同步的验证范围。保留 `6042f78c` 的规范与规格初评，汇总 [0098](0098-review-fixes.md)、[0100](0100-launch-route-validation.md) 与 [0101](0101-launch-argument-denial.md) 的修复及分段复验。同步受影响的当前说明，限于更正陈旧的联调状态和补充本次验收入口。

## 不涉及范围

不修改源码、配置、清单、契约、工单、历史记录或 ADR。不接入企业资料，不发布到共享或生产环境，不开通实际访问权。

## 影响分析

本报告无运行时影响或新增依赖。仅在本地刷新忽略的 Node 构建产物。区分工单验收项、自动化用例和重复执行次数，核对源码、变更目录、链接和锚点。

## 最终实施结果

**指定文件问答通过首批隔离验收。** 截至集成提交 `662d3102`，25 张增量工单的 94 项验收条件均已勾选。修复后分段回归共通过 699 个不同用例，零跳过。首批仅限获准版本的文字层 PDF、TXT 和 Markdown。真实 SSO、IAM、File、网关和助手使用隔离手册与受控模型。未接入企业资料、模型供应商或生产环境。

### 验收与合并

`c1aaacbc` 包含主线 `614142da`。01 的[许可与有效分配契约](../../../file/authorization/version-grants-review.md)在 `0ecb6559` 合入评审稿，`fdff5044` 登记 [File](../../../file/authorization/changes/0004-version-grants-implementation.md) 和 [IAM](../../../iam/authorization/changes/0146-file-version-implementation.md) 的批准范围。02 仅验证合成 PDF。`9e55cf4b` 提交[联合评审稿](../file-qa-review.md)，`52effc8a` 登记 [A、B、C、D 四组批准](0073-file-qa-approval.md)。下表按工单号列出各票的集成提交。

| 增量工单 | 勾选项 | 验收范围 | 合并提交 |
| --- | ---: | --- | --- |
| 01～02 | 9 | [指定版本许可](../../../file/authorization/version-grants.md)、[PDF 文字覆盖](0071-pdf-text-coverage.md) | `d166827f`、`6c7fe58e` |
| 03～07 | 16 | [整件许可与余权](../../../file/authorization/whole-grants.md)、[三种身份读取同版](0079-same-version-access.md) | `d58770d3`、`402e2c07`、`09f35dc9`、`f8a5a108`、`fc19136f` |
| 08～09 | 7 | T11 [可信启动](0078-file-launch.md)、[多版选择](0081-multiple-file-launch.md)和双标签兑换 | `23dc6eae`、`d0bac0f6` |
| 10～14 | 17 | T12 [等待与恢复](0083-wait-recovery.md)、[另询最新](0084-latest.md)，T14 与 R2 [词法查证](0085-lexical-evidence.md)和[多版对比](0086-source-comparison.md) | `b8875129`、`f74cb32f`、`e07e0be8`、`2255713d`、`504c5d4f` |
| 15～17 | 11 | T13 与 R1 [原始行](0087-text-preview.md)、[PDF 页区](0088-pdf-preview.md)与[同版下载](0089-original-download.md) | `8223ff12`、`ad96c3fc`、`68d57d01` |
| 18～19 | 8 | T15 [摘录计量](0090-excerpt-budget.md)和[披露记录清理](0091-disclosure-lifecycle.md) | `113c3b8b`、`aea6fbfb` |
| 20～21 | 6 | T06、T15 与 R3 [真实 SSO 重生成](0092-regeneration.md)、[撤权后的历史与回放](0093-revoked-history.md) | `8a3448ed`、`46fa9f58` |
| 22～23 | 12 | [T10 与 R0](0094-revocation-t10.md)、[T16 与 R4](0095-milestone-t16.md)，含[立即补充与取消](0097-file-steer.md) | `db749d1e`、`6042f78c` |
| 24～25 | 8 | 独立 T12 [来源事件](0077-source-events.md)和[完整对账](0080-source-reconciliation.md) | `7b64a745`、`c6aff13b` |

- 授权覆盖在线委派、独立索引机器和代用户任务。问答、预览、下载与索引各自核权。新增操作默认关闭，隔离环境按应用基线独立发布清单，再分别启用、授权。网关预判，目标服务复核，服务直调同样受控。重排前撤权独立验证，指定文件问答不启用重排或向量检索。
- [原 47 张工单](../../../../.scratch/ai-assistant/issues/)仍为 127/143 项。原 17、18、20、31、32 的真实链路见上表。`f4629345` 仅在[原 29](../../../../.scratch/ai-assistant/issues/29-regeneration.md)末尾追加真实 SSO 证据复用记录，原有内容、依赖和勾选保留。原 25 的真实来源同步只在单租户隔离环境验收。消息缺失或对账不完整时暂停受影响检索，指定版仍可实时核权。
- **完整 Phase 2 仍为 BLOCKED。** 原 30 的私有附件正向流程、完整混合检索等仍待专项验收。首批只验证附件入口关闭，纯扫描件拒绝分析，OCR 不启用。原 40 的稳定清单属于 Phase 4，不能从来源对账推出全量统计。

### 评审修复与复验

`6042f78c` 的初评及原行号保留在文末。[0098](0098-review-fixes.md#评审项与复验入口)按两份报告各自的编号逐项列出修复和测试。`8612f767` 经 `4c55df2a` 合入，分支后缀 26 用于修复，未新增工单。

- **Standards** 修复在线执行中断后的收尾和重复外发、未切换网关的预判、IAM 故障分类与响应校验。将问答规则移回 Assistant，合并重复的执行登记、分派和选版检查。File 在数据库分页，补齐契约输入校验和业务错误映射。
- **Spec** 补验解析途中接管，修复仅有历史版许可时的选版、产物回收后的重新分析、PDF 型号与指标匹配、Markdown 隐藏注释、可见分支的任务控制、装饰图、连续更正与 SSE 首帧重查提示。

[0095](0095-milestone-t16.md)在首次领取前重启，V3 只读一次。[修复后的主场景](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMilestoneBrowserTests.cs)在解析后、提交产物前终止 Worker。旧租约内拒绝抢领，发布 V4 后按原任务接管，V3 前后两次读取均独立核权。两个进程并发重投三次完成通知，仅一次生效。按任务、调用号和证据标识对照 File 与 IAM 审计、模型输入、Run 快照和回放，只有一次推理、一条 75℃、一条未读通知和一个终态。引用高亮 V3 第 32 页的 E001。另询在独立会话得到 V4 的 80℃。撤权后等待任务未送模，旧分支、引用、回放与下载均无受限交付。

### 回归中发现的问题

- [0100 路由清单核验](0100-launch-route-validation.md)　`8612f767` 复跑时，旧脚本无法识别路由表拼接出的路径。`182a68e7` 改为双向核对方法、路径、操作和选择器，覆盖助手 17 项站点操作、内部签发与 File 选版三条路由。17 个错误变体均被拒绝。仅修正静态检查，合入 `8b0a08fb`。
- [0101 多选启动](0101-launch-argument-denial.md)　多选启动时替换已获准的版本，浏览器收到 503，复测结果一致。`3b13498c` 在反向启动的身份、证明及调用号均有效时，将实参不符归为 403 Operation。修正测试读取原始 JSON 的方式后，替换版本和增加文件均在目标与 File 入口返回 403，响应仅有 code 和 correlationId，无启动回执。未扩大许可，合入 `662d3102`。

### 验证记录

修复前，工单 23 的 Node 工作区 340 个用例和 9 次 PGlite 复验通过。工单 22 初测缺 File Admin 的 Vite 和 playwright-core，冻结安装后补跑许可浏览器用例通过。[0096](0096-inventory.md)在 `84447ad0` 补齐 48 项工程登记。下表仅统计修复后分段验证的不同用例。

| 范围 | 独立通过 | 复验内容 |
| --- | ---: | --- |
| Node 工作区 | 351 | Assistant 47、Knowledge 44、其他 11 包 76、API 176、脚本 8。另用 PGlite 复验 9 次，共 360/360。独立检索探针未计入 |
| Python 页区 | 8 | Python 3.13.15、PyMuPDF 1.26.5，另通过编译检查和合成 PDF 进程管道 |
| 助手页面 | 37 | 基础 11、文件问答 19、任务 7，仅作合成资料回归 |
| File Admin | 52 | 浏览器集成。两个前端均通过类型检查和构建 |
| .NET 架构 | 188 | 通用架构 183、IAM 架构 5 |
| File | 28 | 应用层 7、领域层 19、EF Core 1、授权错误映射 1 |
| IAM Gateway | 35 | 站点和网关、授权与同版读取、选版、问答、撤权、来源同步、T16 与 R4 |
| **合计** | **699** | **零跳过** |

- **计数口径**　分组回归去重后 696 项，含 Gateway 32 项。另加 [0098](0098-review-fixes.md#最终实施结果) 的 T16 主场景、选版和 0101 的多选启动共 3 项。单选启动已在 32 项中。重复的架构检查、PGlite 复验、其他开发调试、失败尝试和静态脚本均不另计。
- **分段基线**　网关切换、既有站点和票据 7 项只对应 0098 的网关修复阶段。后续联调按 `8612f767` 及 `182a68e7` 分段核对源码。首次 PDF 浏览器组断言通过，但运行期间清单脚本变动，前后源码摘要不同，弃用该次结果。在 `182a68e7` 重新运行[同版 PDF 问答与预览](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FilePdfBrowserTests.cs)，1/1 通过，前后摘要一致。多源比较首次因 Testcontainers 回收器启动失败未进入业务断言，同环境复跑通过。
- **最终修复范围**　0101 只复跑受影响路径。单选启动在相同运行时代码上通过。最终 `3b13498c` 与合入后的 `662d3102` 文件一致，使用 .NET SDK 10.0.107 构建 Nexus.slnx，零警告、零错误。多选启动 1/1、通用及 IAM 架构 188/188、三份清单检查均通过。只读部署盘点共 495 项、19 步，IAM 验证工程未绑定服务。未在该提交重跑全部 699 项。
- **控制台提示**　14 组通过的 Gateway 测试日志含 `NullReferenceException` 字样。在 `3b13498c` 的最终程序集上跟踪异常并复跑代表组 FileLaunchBrowserTests，1/1 通过，实际抛出该异常 0 次。两条提示均为 ABP Autofac 对测试模块未列入 DependsOn 依赖链、LazyServiceProvider 属性注入存在风险的警告，全文与工单 23 的记录一致。其余 13 组未逐组跟踪异常，仅凭日志无法确认是否实际抛出过该异常。诊断复跑不重复计数。

在集成树的 `nodejs` 目录用 Node 24.19.0 和 pnpm 10.33.4 重新执行离线冻结安装、构建、类型和依赖检查，均通过。沿用原策略跳过 protobufjs 的安装脚本。已核对新生成的 file-flow、file-run 和 file-selection 模块。

集成树的 .NET、Node、File Admin、助手和页区解析共 2639 份非 Markdown 文件，与 `3b13498c` 最终复验时的摘要一致。集成树与 `8612f767` 在 `nodejs`、`fast-api` 下无差异。逐份核对 `nodejs`、`fast-api/page-reader` 和 `fast-api/runner-probe` 的 279 份文件，均与修复后 Node 构建及测试时一致。按路径字节升序逐项拼接路径、空字节和文件内容的 SHA-256 二进制摘要，再取 SHA-256 得到 `00596cac1d7ac5dddaf4a1eef87933560f9bbd6050a49a4f2a8056757bc1c255`。

已检查本次 8 份文档的 322 条仓库链接，含 14 个 Markdown 锚点。变更目录编号、两份初评原文、工单和合并提交、Bash 示例语法与 Git 空白检查均通过。

### 复验命令

在隔离环境按[运行准备](../tasks.md#环境与数据)设置 `NEXUS_PAGE_READER`、`TESSDATA_PREFIX` 和 `ANALYSIS_TEST_IMAGE`。为各组准备专用 PostgreSQL 16 和 pgvector，分别将 `ASSISTANT_TEST_DB`、`FILE_JOBS_TEST_URL`、`FILE_WAIT_VECTOR_TEST_URL`、`NEXUS_R2_TEST_URL` 指向四个临时库，后两库启用 vector。以下 Bash 命令从仓库根目录执行，逐组核对实际运行数和跳过数。

```bash
set -euo pipefail
export npm_config_workspace_concurrency=1 OTEL_TRACES_SAMPLER=always_off
(
  cd fast-api/page-reader
  uv sync --frozen
  .venv/bin/python -m compileall -q ./*.py
  .venv/bin/python -m unittest -v
  .venv/bin/python -I sample.py pdf | .venv/bin/python -I reader.py application/pdf >/dev/null
)
(
  cd nodejs
  pnpm install --offline --frozen-lockfile
  pnpm build
  pnpm typecheck
  pnpm check:deps
  for manifest in modules/*/*/package.json packages/*/package.json services/*/package.json; do
    (cd "${manifest%/package.json}" && node --test --test-concurrency=1 test/*.test.mjs)
  done
  node --test --test-concurrency=1 scripts/*.test.mjs
  (unset NEXUS_R2_TEST_URL && node --test --test-concurrency=1 services/ai-api/test/retrieval.test.mjs)
)
```

按[应用说明](../../../../apps/README.md)在各自目录构建 SSO、IAM Admin、File Admin 和助手，准备 Chrome、开发证书和 Docker。按[真实 T10](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#逐环节撤权与-t10)、[T16 与 R4](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定文件问答-t16-与-r4)和[来源同步](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#file-来源事件与增量消费)分组运行。可从仓库根目录复验关键路径。

```bash
set -euo pipefail
(cd apps/file-admin && corepack pnpm test)
(cd apps/ai-assistant && node --test --test-concurrency=1 test/*.test.mjs)
(
  cd aspnet-core
  export DOTNET_PROCESSOR_COUNT=2 NEXUS_NODE_FILE_ACCESS=1 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1
  project=modules/iam/test/Nexus.Iam.IntegrationTests
  dotnet restore Nexus.slnx
  dotnet build Nexus.slnx --no-restore -m:1
  python3 "$project/Manifests/check_file_launch.py"
  python3 "$project/Manifests/check_disclosure.py"
  uv run --with openapi-spec-validator --with openapi-schema-validator --with pyyaml python "$project/Manifests/check_contract.py"
  dotnet test test/Nexus.Architecture.Tests --no-build -m:1
  dotnet test "$project" --no-build -m:1 --filter 'FullyQualifiedName~IntegrationTests.Architecture'
  for name in FileMigrationTests FileSelectionTests FileLaunchBrowserTests FileMultipleLaunchBrowserTests \
      FilePdfBrowserTests FileComparisonBrowserTests TaskDelegationTests \
      FileRevocationBrowserTests FileMilestoneBrowserTests SourceEventTests; do
    dotnet test "$project" --no-build -m:1 --filter "FullyQualifiedName~$name"
  done
)
./deploy/nexus plan
```

以下两份初评均针对修复前的 `6042f78c`，按原顺序保留发现、建议、版本与行号。

## Standards

审查 `c1aaacbc..6042f78c` 的 83 次提交、420 个变更文件，工作树无未跟踪文件。按 01 和 A/B/C/D 已批准的隔离范围静态审查，未重跑构建和集成测试。下文的 `File/` 指 `aspnet-core/modules/file/src/`，`API/` 指 `nodejs/services/ai-api/src/`，`助手/` 指 `nodejs/modules/assistant/core/src/`。

### 明确违反规范

1. **高 · 在线执行中断后无法收尾，异常重试又可能重复送模。** `助手/file-launch.ts:176–204,231–233` 先提交不含快照的执行记录，重试只认 `r.snapshot IS NOT NULL`。若在写入快照前重启，原请求重试冲突，删除始终返回 busy，且 `助手/file-recovery.ts:52–56` 只补查有关联任务的记录。若外发后抛错，catch 又直接 `DELETE FROM assistant.file_runs`，重试可再次发送。违反 `nodejs/AGENTS.md:24–26` 和 `docs/ai/adr/0003-execution.md:15` 对幂等、失租和可追踪结果未知状态的要求。建议持久化执行租约和外发状态，超时补查后转可追踪终态，禁止把未知结果当未发送重试。补测进程退出及外发成功后发布失败两种情况。

2. **高 · 缺少切换标记时，部分 File 新入口未经网关预判即转发。** `aspnet-core/framework/src/Nexus.Bff/Middleware/SessionMiddleware.cs:84–96` 只拒绝版本路径下的 grants 和 eligibility。`Endpoints/BffEndpoints.cs:88–93` 在没有 File.Cutover 时跳过授权中间件，`File/Nexus.File.HttpApi/Controllers/VersionGrants/VersionGrantController.cs:24–42,48–62` 的选版、启动、委派许可、来源、余权及整件许可路由仍进入转发器。目标 `FileSessionFilter.cs:168–176` 尚会拒绝，未发现因此直接获得数据。违反根 `AGENTS.md` §5 的网关独立预判及 `docs/iam/authorization/integration.md:23` 的拒绝时目标零到达要求。建议按受控路由集合统一拒绝未切换流量，逐条断言目标请求数为零。

3. **高 · 执行器凭据故障被视为用户撤权。** `API/file-launch.ts:112–115,195–196`、`API/file-job-verify.ts:29–32,80`、`API/file-answer-worker.ts:27–30,109–110`、`nodejs/packages/file-access/src/online.ts:71–75` 均丢弃 IAM 的错误码。401 Caller 被映射为无权，任务路径可进一步写入 Failed/revoked 并清除任务证明（`助手/file-recovery.ts:157–167`）。违反 `nodejs/AGENTS.md:24` 的错误分类和 `docs/ai/assistant/file-qa-review.md:191` 的 Caller 转 503 规则。建议按状态及受控错误码联合解析，单测 Caller、Subject、Operation、Revision 和不完整错误响应。

4. **中 · 部分跨服务响应未拒绝歧义字段。** `nodejs/packages/file-access/src/iam.ts:23–40` 默认 `unique = false`，`online.ts:75,108` 读取委派回执和版本元数据未启用唯一性检查。`nodejs/modules/knowledge/core/src/source-authority.ts:69`、`index-machine.ts:63` 和 `API/file-job-verify.ts:41–53` 直接 JSON.parse，重复键已被覆盖，后续字段数和结构比对无法发现冲突。最后一处还用真值检查 sourceId、decisionId、snapshot，非字符串也能原样参与比对。违反 `nodejs/AGENTS.md:24` 的边界校验和 `docs/ai/assistant/file-qa-review.md:25–26,85` 的冲突拒绝与响应矩阵要求。建议统一使用拒绝重复键的有界解码器并按契约检查标识类型和非空 UUID。

5. **中 · Node 宿主直接决定检索、证据复用和发布规则。** `API/file-answer.ts:92–102,119–193` 在宿主内按资料类型选检索策略、登记证据、重排和核验，`API/file-launch.ts:212–235,316–345,369–411` 直接决定披露、派生、任务分流及证据能否交付。违反 `nodejs/AGENTS.md:8–9,17–18` 的宿主不承载业务规则及共享用例要求。新入口若绕过这套路由就无法复用完整规则。建议将用例放入 Assistant，注入 Knowledge、Model、File 端口，宿主保留装配、身份及 HTTP 事件处理。

6. **中 · File 在内存分页，按分配循环查库。** `File/Nexus.File.EntityFrameworkCore/Repositories/VersionGrants/EfCoreVersionGrantRepository.cs:31–39` 对全部许可连接行调用 `ToListAsync`。`File/Nexus.File.Application/VersionGrants/VersionGrantAppService.cs:122–134` 再去重、序列化全量记录、Skip/Take，每读 50 行重复加载全部结果。同文件 143–149、292–306、322–328、349–350 及 `FileReads/FileReadAppService.cs:107–114` 又在循环中逐组查库。违反 `aspnet-core/AGENTS.md` §6 的数据库分页、避免循环查询与无界加载要求。建议在仓储按范围批量匹配，在数据库按版本去重取 51 项，以独立修订值保持游标失效语义。

7. **中 · 授权契约把基本校验留给 HTTP 过滤器。** `File/Nexus.File.Application.Contracts/VersionGrants/Inputs/{VersionGrantInput,WholeGrantInput,ServiceGrantInput,InspectGrantInput}.cs` 只定义属性，`File/Nexus.File.HttpApi/Filters/VersionGrantFilter.cs:107–128,190–197` 才检查用途、主体、组织及版本范围。`VersionGrantAppService.cs:213–229` 的整件授予甚至直接把版本传为 null，不检查 DTO 的 VersionScope。违反 `aspnet-core/docs/coding-conventions.md`「应用用例的拆分与复用」中 Contracts 负责范围、格式与基本字段关系的规则。建议将基本约束放在契约验证器，保留 HTTP 严格键检查，覆盖绕过 MVC 绑定时的非法组合。

8. **中 · File 将 HTTP 状态码当作业务异常。** `File/Nexus.File.Application.Contracts/VersionGrants/VersionGrantFailure.cs:3–13` 定义 `VersionGrantFailure : Exception`，只存 int status。`VersionGrantAppService.cs:130–131`、`FileReads/IndexScopeAppService.cs:38–41` 等均直接抛 409。违反 `aspnet-core/AGENTS.md` §2.1、§5 的 HTTP 映射归适配层、可预期业务冲突使用集中错误码和 BusinessException 的要求。应用调用方无法区分游标失配和来源修订冲突。建议使用稳定内部错误码，过滤器继续按公开契约统一映射。

### 需判断的代码异味

- **可能的 Duplicated Code** · `助手/file-launch.ts:181–192` 和 `助手/file-recovery.ts:33–44` 两次实现 `ON CONFLICT (conversation,request) DO NOTHING` 后按原问题和快照回查。两条路径的幂等处理会随状态修复发生分歧。建议抽取同一模块内的执行登记与重放判定。
- **可能的 Repeated Switches** · `API/file-launch.ts:160–192,441–455` 用 `routeAction === 'Delete'` 等分支判断方法，再逐项选择操作和校验器，末尾另列路由。新增操作必须在多个位置同步。建议用同一张路由配置表关联方法、路径、选择器与校验器。
- **可能的 Data Clumps** · `助手/file-jobs.ts:5–18`、`助手/file-launch.ts:15–31`、`助手/file-answer.ts:52–58` 多次声明 `{ fileId: string; versionId: string }`，前两处还各自检查 UUID、数量和去重。建议在 Assistant 内复用版本对类型及有序选择校验，保留各操作独立的请求校验。

**本轴共 11 项，明确违规 8 项，判断项 3 项。最严重的是在线执行没有可靠的中断收尾及外发幂等保护。**

## Spec

核对 `c1aaacbc..6042f78c` 共 83 个提交、420 个变更文件的范围，未跟踪文件为空。下列「规格」均指 `.scratch/ai-file-qa/spec.md`。已读 25 张增量工单、联合批准范围和 0095。用 Node 24.19.0 在内存中转译当前 TypeScript 复现标注的样例。其余为代码和用例审查，未在本轴重跑整套站点联调。

### 缺失或部分覆盖

1. **高 · T16 未验证在途解析中断后的接管与完成通知重投。** 规格 197「解析中显示等待，断开 SSE、重启 Worker 并发布 V4。重复且并发投递完成通知」。`aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMilestoneBrowserTests.cs:41–58` 在 V4 发布前只调用 pending，且断言原文读取仍为零。`nodejs/services/ai-api/test/file-wake.mjs:69–73` 的 pending 只列待办，三个 wake 争抢后才在 `nodejs/services/ai-api/src/file-answer-worker.ts:84–108` 首次读取、解析和作答。已验证重复领取只有一次生效，尚不能据此确认解析中断、旧租约失效和解析完成通知重投后的唯一交付。应在实际解析开始后中断并接管，按同一 Run 核验恢复和重复通知。规格 201 要求完整 T16，`docs/ai/assistant/changes/0095-milestone-t16.md:21,27` 的独立通过结论证据不足。

2. **高 · 只获准历史版时找不到问答入口。** 规格 35「从文件列表选择当前版，或从详情选择历史版」。`aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Repositories/VersionGrants/EfCoreVersionGrantRepository.cs:31–36` 只列获准当前版。`apps/file-admin/src/views/file-qa/index.vue:76,99–102` 仅给这些行显示版本详情。仅授 V3 后发布未授权 V4，重新进入列表时整个手册消失，用户无法新选仍获准的 V3。需提供从获准历史版本进入详情的途径，并保持 V4 不可见。

3. **中 · 解析产物回收后，已确认的重新分析无法重新取数。** 规格 143「依据失效时只提示重新分析，待用户明确范围后重新取数」。`nodejs/services/ai-api/src/file-launch.ts:316–337,436` 在 reanalyze 分支跳过普通提问的就绪检查与等待登记。`nodejs/services/ai-api/src/file-answer.ts:127–130` 只取现有解析结果。临时产物经 Knowledge 的 forget 回收后，确认原版范围仍返回 409 Conflict，刷新也不会安排解析。`FileRegenerationBrowserTests.cs:103–143` 仅制造错引用，解析结果仍在。需覆盖回收后按原版排队、恢复并保留原分支。

### 非需求新增行为

未发现明确越界的功能。来源同步在 24、25 独立验收，隔离重排与立即补充属于已批准的 T10、R4 范围。未将生产接入、完整 Phase 2、共享语义检索或私有附件列为本期缺失。

### 实现偏差

4. **高 · PDF 忽略完整型号和指标，发布不匹配的温度上限。** 规格 129「以精确编号、关键词和中文词法找依据」。`nodejs/modules/knowledge/core/src/pages.ts:115–129` 只从纯文字 PDF 问题提取一个报警码，`alarm.ts:1–4` 将连字符视为编号边界。已复现仅含「E001 上限为 75℃。」的 PDF 输入，问「E001-A 上限是多少？」或「BS-90 E001 的压力上限是多少？」都能在 `nodejs/modules/assistant/core/src/file-answer.ts:23–32` 发布「E001 的温度上限是 75℃。」。应像 TXT 一样核对完整标识和所问指标，无法支持时提示缺证。

5. **高 · Markdown 注释参与查证并放大原文额度。** 规格 141「核验归属、当前许可、内容、关键数值和单位后才发布」，153「隐藏内容、重复文字层和未核验 OCR 不扩大分母」。`nodejs/modules/knowledge/core/src/structured.ts:28–39`、`text.ts:30–40` 只排除围栏代码和标题。已复现多行 HTML 注释内的 E001 旧值成为唯一证据。`nodejs/services/ai-api/src/file-answer.ts:146–148` 把原始行交给 `nodejs/modules/assistant/core/src/excerpt.ts:45–53` 全量计数。300 个注释字符加标记及 13 字正文被计为 320 字，允许摘录全部 13 字，实际 10% 上限仅 1 字。需按可见正文选择和计量，同时保留原行映射。

6. **高 · 从任务列表返回较早分支会操作另一个任务。** 规格 123「按原执行与调用关系恢复」「取消只解除本人的等待」。`apps/ai-assistant/src/TaskList.vue:57` 带目标 Run 跳转，`App.vue:319–321,568` 按 branch 显示问题，但 `App.vue:64–68,152–157,190,643–645` 始终对会话末轮轮询、补充和取消。同一用户在双标签提交两个等待问题，打开第一项后按停止会取消第二项。若末轮已结束，第一项又没有控制和轮询。应按当前可见分支绑定 Run，并加双等待任务回归。

7. **中 · 加上装饰图改变相同文字问题的命中结果。** 规格 133「装饰图片不影响文字处理」。`fast-api/page-reader/reader.py:76–81` 将任意图片或绘图记为 graphics，`nodejs/modules/knowledge/core/src/pages.ts:120–123` 随之对整个文档启用严格问句格式。已复现「请核实手册中 E001 的上限，简短回答」在同一文字层无图时命中，加 graphics 后缺证。应保留覆盖提示，对独立可核验的文字问题使用一致规则。

8. **中 · 连续两次更正编号后查不到已有条款。** 规格 199「重跑 R4 的立即补充」。`nodejs/modules/assistant/core/src/file-recovery.ts:75–81` 使用 `run.ts:313–321` 移除早先编号，残留空的「更正为」。`nodejs/modules/knowledge/core/src/selected-text.ts:18–23` 只去掉后接编号的更正前缀。已复现「E001 上限」更正为 E002 可命中，继续更正为 E003 后，即使有独立 E003 条款也无结果。应去掉已被替代的更正指令，保留其他限制条件。

9. **中 · 另询最新版的 SSE 首发丢失重查提示。** 规格 127「交付前若已出现 V5 则停止并提示重查」。`apps/ai-assistant/src/api.ts:57–60,105–109` 对普通请求解析 409 错误码，事件流只传状态码。用同一 409 Recheck 响应复现快照能读到 Recheck，SSE 的 code 为 undefined，`App.vue:94,195–199` 因而让用户回 File Admin 重选。现有 `apps/ai-assistant/test/file-qa.test.mjs:326–332` 只覆盖快照轮询。应在提交成功和首帧之间换版，断言事件流也提示重查。

共 9 项，部分覆盖 3 项、超范围 0 项、实现偏差 6 项。最重要的是第 1 项，当前自动化证据不足以支持完整 T16 独立放行。

**Standards 初评 11 项**（明确违规 8、判断 3），最严重的是在线中断后无法收尾且可能重复送模。**Spec 初评 9 项**（部分覆盖 3、超范围 0、实现偏差 6），最严重的是 T16 缺少解析途中接管与完成通知重投的验证。
