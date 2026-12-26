# 指定版本后台任务

[工单 06](../../../.scratch/ai-file-qa/issues/06-task-delegation.md)只开放隔离装配。在真实 SSO、IAM 和 File 上使用测试手册。普通个人会话、合成任务和旧 Worker 不能恢复这里的任务。正式问答、历史及下载入口仍按各自工单接入。

## 提交、恢复与结果

- 在受信上游完成发起人、助手、场景、Run 与所选版本校验后，使用 [fileJobSite](../../../nodejs/services/ai-api/src/file-job-execution.ts) 提交。只从服务端记录取 runId 和 1～10 对去重的文件及版本 UUID。IAM 按 [FileJobs](file-jobs.json) 的 FileQa.Run 核验当前会话、应用准入和 RunFileQa 功能。提交成功才插入受限记录并返回仅含 taskId 的消息。运维队列只传这一条消息，丢失通知时从 pending 补查。
- [openFileJobs](../../../nodejs/modules/assistant/core/src/file-jobs.ts) 使用每租户独立的 Assistant PostgreSQL 库。首次部署由迁移身份运行 migrate 建立 assistant.file_jobs。id、actor、proof、run_id 和 selection 由提交端写入，run_id 唯一。执行器只读取实参、领取租约、登记或清除在途调用并写入受限处理结果。取消操作必须在站点另行授权后按本人和任务号执行。为各身份授予最小列权限，核对端只需读取状态和 verification。禁用敏感参数日志与数据库绑定值采集，限制备份访问。证明仅限任务记录，完成和取消后清空。禁止迁入无发起关系的旧任务。
- [fileJobWorker](../../../nodejs/services/ai-api/src/file-job-execution.ts) 只接收任务执行器及专用 Worker 服务身份。每次领取或超时恢复重做准入。默认总时限五分钟，逐次申请一分钟租约和独立调用号，单次读取及处理信号上限 50 秒。处理器须响应取消。调用结束清除登记，旧租约不能提交结果。进程中断由超时接管。失败时拒绝读取或交付，由调度端区分授权拒绝和依赖异常并限制重试。允许重新读取，处理器必须只做可安全重试的受限处理。
- 使用 [registerFileJobVerification](../../../nodejs/services/ai-api/src/file-job-verify.ts) 在内网 HTTPS Fastify 实例独立装配 POST /internal/ai/file-tasks/{taskId}/verify。只信任受控代理。该操作使用 [FileQa](file-qa.json) 的 FileQa.VerifyTask，经 IAM 核实专机、功能 Assistant.FileQa.VerifyTask 与 QaTask/Read/verify 全局用途，字段为空。与本地未取消记录比对全部实参和有效租约，完全匹配才返回 204。不得挂至公开代理。
- 退出后执行不依赖原登录。受限处理结果由 fileJobSite.result 按新会话主体和每个所选版本的在线 Check 重核。仅供已经授权的个人结果用例使用，不能直接把处理器输出转为页面、模型、下载或 SSE 响应。

## 部署与回退

按 [IAM 绑定](../../iam/authorization/file-qa-jobs.md) 和 [File 配置](../../file/authorization/file-qa-online.md) 分别配置 authority、issuer、file 的固定 HTTPS 根地址与 sourceRevision、targetRevision。站点持有 submit 和 online，任务端持有 worker 和 issue，服务各自使用独立的 clientId、secret、credential。核对端只持有 Assistant 服务执行器凭据、IAM 专机客户端标识和 Assistant 目录版本。默认关闭，不提供共享凭据或通用回退路径。回退先停提交、任务领取及委派绑定，保留未完成记录、防重状态与审计，隔离未升级节点。
