# 0097 指定文件问答等待期间立即补充

## 变更背景

[工单 23](../../../../.scratch/ai-file-qa/issues/23-milestone-t16.md) 的 R4 需要在等待解析时补充条件。[联合评审](../file-qa-review.md)已纳入此操作，[0073](0073-file-qa-approval.md)已登记批准。当前指定文件入口只接受取消。

## 变更内容与范围

功能变更。助手前端在获准且等待时显示「立即补充」。Node 的 POST /api/ai/file-qa/runs/{runId}/commands 按 action 区分 steer 和 cancel，复核主体、本人会话与选版。持久化命令回执，恢复原 Run 时使用补充条件。同步助手清单与当前文档。Knowledge 的指定文本检索将独立的更正与输出格式指令从条款关键词分离，保留编号及业务限定。

## 不涉及范围

不开放排队追问，不变更普通会话、来源、处理队列、版本选择、模型治理、其他格式或企业资料。IAM 与真实联合验收由工单 23 另行登记。

## 影响分析

Assistant 应用的 FileQa.Steer 与 Assistant.FileQa.Steer 默认关闭，独立授予本人 QaConversation 的 Edit / steer、text 写及 commandId 读。沿用既有站点与服务双重鉴权、Worker 代用户资格及来源复核。不新增跨模块依赖。命令须可重试、与取消互斥且不会重复触发模型。

## 最终实施结果

[任务恢复](../file-jobs.md#指定文本等待与恢复)在同一事务保存补充回执与生效问题，使旧租约失效，保留原提问的重试匹配条件。历史、通知和恢复使用同一有效输入。模型发送已预留或任务已终止后拒绝新补充。复用已有测试文件，无新增工程入口。

- Build Verification 使用 Node.js 24.19.0 和 pnpm 10.33.4。Node 与助手前端均通过冻结安装，assistant-core、knowledge-core、ai-api 分别构建通过。助手前端通过类型检查和构建。
- Static Analysis 通过 Node 依赖边界检查、[FileQa 清单检查](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_file_launch.py)和本地链接检查。
- Unit Test 与 Integration Test 使用独立 PostgreSQL 16、pgvector。助手核心与 API 的 file*.test.mjs 通过 44/44，指定文本检索通过 11/11。覆盖并发重试、跨用户拒绝、原请求重放、失租、取消、外发预留及编号更正。助手前端仅补充与仅停止两项专项验证通过。
- [真实 R4 补充与取消联测](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMilestoneBrowserTests.cs)的 Amended_run_recovers_once_without_notification_and_cancelled_peer_stays_stopped 通过 1/1。真实 SSO 下把 E002 更正为 E001，追加输出要求，重复命令返回各自原回执。撤权后网关与服务直调均拒绝。重启后补查只发送一次更正后的问题，取消的另一项任务保持停止。
- Integration Test 在助手应用根目录设置 ASSISTANT_TEST_DB 与 NEXUS_PAGE_READER，用 node --test --test-concurrency=3 分组执行 test/*.test.mjs。基础 11/11、file-qa 17/17、tasks 7/7，共 35/35，无跳过。包含上述前端专项，合成场景仅作回归。

其他 T16 和 R4 场景由工单 23 汇总，本记录不单独判定里程碑。
