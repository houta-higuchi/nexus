# 0094 指定文件问答独立撤权与 T10

## 变更背景

[工单 22](../../../../.scratch/ai-file-qa/issues/22-revocation-t10.md)按[获准范围](0073-file-qa-approval.md)在隔离环境汇合三类身份同版读取与后续问答交付。首批问答不调用重排，需要独立验证其出站前撤权。

## 变更内容与范围

复用真实 IAM、File、网关、浏览器与任务。补齐 FileQa.Rerank 内部清单与任务当前许可，在隔离执行器以实际候选经 Knowledge 和 Model 重排。先证明获准交付，再分别在等待、恢复、重试、工具、重排、模型出站、发布与用户读取前撤权。核对受控接收端、响应、持久状态与审计，复验换人、取消、停用与依赖故障。在部署清单中仅将新增的 Knowledge 重排测试归为验证入口，不增加可部署服务。

## 不涉及范围

不接入企业资料、生产或共享环境，不开放常规重排、向量检索或私有附件，不替代 T16 或完整 Phase 2。

## 影响分析

遵循[联合契约](../file-qa-review.md)。新增内部操作默认关闭，隔离执行器和测试用户角色需分别明确授权。本次沿用既有 IAM 决策、File 版本检查和模型数据策略，无新 HTTP 入口或模块依赖。[IAM 实施登记](../../../iam/authorization/changes/0168-revocation-t10.md)。

## 最终实施结果

首轮真实站点的 V3 问题给出 75℃，受控重排端却没有收到候选，新增断言失败。随后抽取既有检索使用的候选排序入口，按原有 Model 策略逐次核对，只有[隔离任务执行器](../file-jobs.md#隔离任务重排)能装配该接收端。普通问答保持关闭。独立重排使用本次工具取得的实际原版候选，不调用向量检索或新增企业索引。

[逐环节撤权测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileRevocationBrowserTests.cs)对同版登记九个独立问题。浏览器关闭订阅后逐项重启 Worker。输入为受限测试手册，E001 上限 75℃，E002 的 85℃ 不得发送。首个问题只取一次 V3 正文，后续任务使用已就绪的隔离解析结果，重新核权。

| 触发时机 | 重排接收次数 | 推理接收次数 | 可观察的结果 |
| --- | --- | --- | --- |
| 首个问题获准 | 1 | 1 | 完成并交付 75℃ |
| 等待时撤权、准入响应丢失后撤权再重试、工具前撤权、重排前撤权，各一次 | 0 | 0 | File 拒绝，恢复许可后仍只可读失败状态 |
| 推理前撤权 | 1 | 0 | 既有重排许可不授权推理 |
| 发布前撤权 | 1 | 1 | 已有推理结果未作为答案保存 |
| 单独撤销重排功能 | 0 | 0 | IAM 拒绝，未绕回普通问答 |
| 已发布、首次交付前撤权 | 1 | 1 | 网关及直调不能取回快照或事件，重授后可读原回答 |

每个受限任务的 File 实际调用号由公开请求取得。以对应 File 审计的 decisionId 查询 IAM，确认两跳属于同一链、同一 Worker 服务、本次 qa 用途。IAM 核准委派不等于 File 仍许可。文件许可撤回后最终检查为 404，重排功能撤回时 IAM 的用途决策为 403。每次恢复用户许可后重新读取持久结果。再次投递所有任务均未产生新读取或发送。

### 验证命令和基线

- 46fa9f58 加本票默认关闭清单和 IAM 执行器允许项，使用[联调命令](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#逐环节撤权与-t10)启用真实 Node、浏览器。OnlineDelegationTests、IndexReadTests、TaskDelegationTests 共 4/4，包含同一 V3 三身份、同次快照、凭据替换、恢复、两跳间撤权和依赖故障。新增撤权专项与 IAM 架构 6/6，历史专项 1/1。VersionGrantTests 两项 HTTP 场景通过，另两项浏览器场景最初缺少 File Admin 的 Vite 与 playwright-core。
- 同步 84447ad0 后，沿用同源 SSO、IAM Admin 与 File Admin 构建，助手应用在自身目录执行 pnpm build 和 pnpm typecheck。Node 24.19.0 下在 nodejs 执行 pnpm --filter @nexus/ai-api build、pnpm check:deps，以及 @nexus/knowledge-core 和 @nexus/ai-api 两包 typecheck，均通过。补齐 File Admin 冻结依赖后，VersionGrantTests 的浏览器用例与 WholeGrantTests 2/2 通过，FileLaunchBrowserTests 1/1。重排及逐环节撤权与 IAM 架构复验 6/6。在 aspnet-core 执行 dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1、python3 modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py 和 dotnet test test/Nexus.Architecture.Tests -m:1 --filter FullyQualifiedName~Architecture。构建及清单通过，通用架构 183/183。
- Node 使用独立 PostgreSQL 16 与 pgvector 库配置 FILE_JOBS_TEST_URL、FILE_WAIT_VECTOR_TEST_URL、ASSISTANT_TEST_DB、NEXUS_R2_TEST_URL。执行 `node --test --test-concurrency=1 modules/knowledge/core/test/rerank.test.mjs modules/model/core/test/outbound.test.mjs modules/assistant/core/test/file-*.test.mjs services/ai-api/test/{file-answer-processing,file-job-verify,file-launch,retrieval}.test.mjs`，33/33。
- 根据 [0096](0096-inventory.md)补登重排测试。根目录 sh -n deploy/nexus、python3 -m compileall -q deploy、uvx --offline mypy deploy 和 ./deploy/nexus plan 通过。492 项中新增测试归 test，服务为空。python3 -m unittest discover -s deploy/tests -v 通过 62/62。
- 84447ad0 上独立复验 FileLexicalBrowserTests、FileWaitBrowserTests、FilePreviewBrowserTests、FileDownloadBrowserTests 4/4。前两组验证撤销邻段权限、退出后恢复、恢复前撤准入、停用和取消，后两组分别撤预览或下载，检查网关、直调、实际内容、响应头与审计。08 和 13 的详细输出中有 ABP 模块装配提示，包含 NullReferenceException 字样。08 诊断复跑通过，测试进程的同类首次异常计数为零。
- 84447ad0 上复验 TaskDelegationTests.Same_version_is_protected 1/1。补充首次兑换前撤权后，用 dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --no-dependencies 重编测试，[历史与首次兑换](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileHistoryBrowserTests.cs) 1/1。签发成功后撤权不再交付，重授后同一标识可兑换。历史、派生摘要、重生成、快照、SSE 和引用逐项恢复再撤回，核对网关与服务直调的状态、内容和响应头。

以上通过组均零跳过。真实 T10 与指定文件问答 R0 在隔离环境通过。按增量规格保留原工单 17、31 的历史勾选与评论。本次未执行正式 T16、生产切换或企业资料接入。
