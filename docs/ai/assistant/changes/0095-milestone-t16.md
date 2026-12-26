# 0095 指定文件问答正式验收

## 变更背景

按[第 23 票](../../../../.scratch/ai-file-qa/issues/23-milestone-t16.md)和[批准结果](0073-file-qa-approval.md)，在第 22 票合入后的 db749d1e 上补足同一次执行的真实证据和 R4。原合成回归未覆盖真实委派和 File 执行。

## 变更内容与范围

功能验证。沿用[已确认观察入口](../../../../.scratch/ai-file-qa/spec.md#testing-decisions)，通过真实 File Admin、SSO、IAM、File、助手、独立 Worker 和受控模型，按浏览器 Run、证据、实际任务与 File 调用关联验证。覆盖指定 V3、原文、另询最新、撤权、补充、取消、补查、重连和并发。补齐真实等待任务的 [IAM 补充决策](../../../iam/authorization/changes/0169-file-qa-steer.md)，同步验收文档和工单，核对工程登记。

## 不涉及范围

不改既有 ADR、原 AI 工单、生产配置或实际访问权。不接入企业资料，不开放附件、OCR、混合检索、索引同步、全量统计或完整 Phase 2。

## 影响分析

无新增模块依赖。按[联合评审](../file-qa-review.md)切分用户问答、预览、下载和代用户处理。隔离首次发布才显式启用各用途，分别校验应用、本人、角色、字段和版本。模型接收端旁证只保存隔离任务号及证据号，不把任务号送入模型。新增用例按本地计划检查归属，不部署。

## 最终实施结果

指定文件问答通过独立隔离验收。以 db749d1e 加本票和[等待补充](0097-file-steer.md)为基线，按[联调工程说明](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定文件问答-t16-与-r4)分段运行。SSO、IAM Admin、File Admin 静态站点复用前逐一比对各自构建提交至本基线的源码差异，均为空。助手与 Node 在本工作树构建。

- Build Verification 与 Static Analysis 通过 dotnet restore Nexus.slnx、dotnet build Nexus.slnx --no-restore -m:1、通用架构 183/183、IAM 架构 5/5，以及 check_file_launch.py、check_disclosure.py、node --check 和 ./deploy/nexus plan。新增 C# 用例属于已登记 IAM 验证工程，Worker 脚本已登记为 test，两者均不绑定服务。17 个相关 Markdown 文件的 607 个本地链接和锚点检查通过。
- Python 3.13.15 与 PyMuPDF 1.26.5 通过 uv sync --frozen --offline、compileall、unittest 8/8 与单样本管道。干扰手册初测缺完整问句，补入后核对仅干扰手册逐字包含该问题，五版和干扰手册均在第 32 页区分 E001 与 E002。
- 真实站点分段通过 FileLatestBrowserTests、FilePdfBrowserTests、FileAnswerBrowserTests、FileRegenerationBrowserTests、DisclosureRetirementTests、FileDisclosureBrowserTests、FileRevocationBrowserTests，各 1/1。TXT 中 V5 交付前换版提示重新查询，不可见新版不暴露版本和值。PDF 图文与纯扫描拒绝路径、问答事实核验、附件控件关闭、附加来源经网关和直调均被拒绝、原证据跨分支重绑、按原文位置跨分支计量、永久删除后清理、独立重排与逐环节撤权均已复验。
- [立即补充与取消](../../../iam/authorization/changes/0169-file-qa-steer.md) 1/1。原问题 E002 上限改为 E001，追加「仅列出条款」。补查恢复时两个条件各生效一次，另一人取消后无回答。
- [真实主流程](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMilestoneBrowserTests.cs) 1/1。两人等待，断开 SSE 并发布 V4。新进程重读原任务，两个进程并发投递三次，只有一次领取成功。按任务号、文件与版本标识、调用号核对 File 原文与最后核验的审计，再按决策号关联 IAM 两跳。按同一任务实际送模的证据号核对 Run 快照、原版引用和恢复水位。V3 只读一次且仅出站 E001，重启助手后只有一条 75℃、一条未读完成通知和一个终态。第 32 页高亮覆盖 E001 且避开 E002，独立下载仍定位 V3。事故原因追问缺证且无新增出站。另询在新会话等待 V4 后回答 80℃，原分支持续指向 V3。再生成原分支后撤回唯一的整件问答许可，另一人待恢复任务未送模，重启后列表、旧分支、搜索、重生成、引用、SSE 与下载均无受限交付。
- 初测给隔离管理员同时配置预览与下载时，两个用途占用同一配置项，导致授权返回 404。改为分项登记并保留 Worker 仅问答。复跑时页面已追加 branch，测试误把分支号当成会话号，重生成请求返回 404。改为按名称读取 fileConversation，并与完成通知中的会话号比对，重跑通过。只修正测试装配和取值，未放宽服务授权。
- Node 24.19.0、pnpm 10.33.4 冻结安装，pnpm build、pnpm typecheck 和 pnpm check:deps 通过。按[工作区隔离环境](../tasks.md#数据库与工作区)逐包运行 test/*.test.mjs 和工作区 scripts/*.test.mjs。Assistant 42、Knowledge 43、其他包 74、AI API 173、脚本 8，计 340 项。另在 PGlite 复验 9 次，合计 349/349。[助手应用](0097-file-steer.md)构建、类型检查与浏览器 35/35 通过，回环演示只作回归。上述各组最终通过的测试均无跳过。

### 验收证据范围

以下按已验证入口和受影响程度复核，保留各专项实际基线。原 AI 工单的勾选与 Comments 不变。过往专项没有计入本轮执行次数。

| 条件 | 联调依据与边界 |
| --- | --- |
| T10、R0 | [0094](0094-revocation-t10.md) 在 46fa9f58 和 84447ad0 上分段验证授权分配、三类身份同版、换人、停用、撤权、独立重排及故障，覆盖原 17、31。另有[同版身份替换和双跳](0079-same-version-access.md)。索引机器和重排仅在各自专项出现。 |
| T11、原 18 | [受信启动](0078-file-launch.md)与 [f0f135de 多选](0081-multiple-file-launch.md)覆盖 File Admin、SSO、首次兑换时限、双标签、错主体、重复组合、选版上限和小屏。同版追问见[文本复验](0082-text-answer.md)。私有附件只验入口关闭。 |
| T12、原 20 | [等待与退出](0083-wait-recovery.md)及 0094 的 FileWaitBrowserTests 复验退出后重新准入、独立取消、故障及重试。指定版按需处理，无共享索引写入。另询最新由 [FileLatestBrowserTests](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileLatestBrowserTests.cs)验证未交付时换版、重查和隐藏不可见版本。 |
| T13、R1 | [TXT 与 Markdown](0087-text-preview.md)及 0094 的复验验证原始行、标题、空行、版本与撤销预览。[文字层 PDF](0088-pdf-preview.md)验证区域、未分析图纸和扫描、纯扫描拒绝。下载另见[独立许可](0089-original-download.md)。 |
| T14、R2 | [中文词法与邻段](0085-lexical-evidence.md)及 0094 的复验覆盖编号、中文词法、无权邻段、撤权及故障。[多源比较](0086-source-comparison.md)在 8223ff12 上验证同版和多版冲突、适用范围及外发前撤权。指定资料只使用获准原文，不以此证明完整混合检索。 |
| T06、T15、R3、原 29 | [文本事实与伪造引用](0082-text-answer.md)、[真实 SSO 重生成](0092-regeneration.md)、[历史与回放](0093-revoked-history.md)核对错误单位、数值、未知及跨执行引用、分支重绑、撤权和无重复取数。 |
| T15 计量 | [4b3b905d 位置和额度](0090-excerpt-budget.md)验证 80、200、1000 和 10% 边界、280 + 50 − 30 = 300、跨设备并发及交付不明。[生命周期](0091-disclosure-lifecycle.md)复核重连、跨分支、删除、再授、重解析与不可恢复凭据。按位置去重仅适用具备可靠文字映射的摘录。PDF 不开放逐字摘录。 |
