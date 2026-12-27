# 指定版本后台任务

[工单 06](../../../.scratch/ai-file-qa/issues/06-task-delegation.md)只开放隔离装配。在真实 SSO、IAM 和 File 上使用测试手册。普通个人会话、合成任务和旧 Worker 不能恢复这里的任务。指定文本等待按下文独立装配，正式问答、历史及下载入口仍按各自工单接入。

## 提交、恢复与结果

- 在受信上游完成发起人、助手、场景、Run 与所选版本校验后，使用 [fileJobSite](../../../nodejs/services/ai-api/src/file-job-execution.ts) 提交。只从服务端记录取 runId 和 1～10 对去重的文件及版本 UUID。IAM 按 [FileJobs](file-jobs.json) 的 FileQa.Run 核验当前会话、应用准入和 RunFileQa 功能。提交成功才插入受限记录并返回仅含 taskId 的消息。运维队列只传这一条消息，丢失通知时从 pending 补查。
- [openFileJobs](../../../nodejs/modules/assistant/core/src/file-jobs.ts) 使用每租户独立的 Assistant PostgreSQL 库。首次部署由迁移身份运行 migrate 建立 assistant.file_jobs。id、actor、proof、run_id 和 selection 由提交端写入，run_id 唯一。执行器只读取实参、领取租约、登记或清除在途调用并写入受限处理结果。取消操作必须在站点另行授权后按本人和任务号执行。为各身份授予最小列权限，核对端只需读取状态和 verification。禁用敏感参数日志与数据库绑定值采集，限制备份访问。证明仅限任务记录，完成和取消后清空。禁止迁入无发起关系的旧任务。
- [fileJobWorker](../../../nodejs/services/ai-api/src/file-job-execution.ts) 只接收任务执行器及专用 Worker 服务身份。每次领取或超时恢复重做准入。默认总时限五分钟，逐次申请一分钟租约和独立调用号，单次读取及处理信号上限 50 秒。处理器须响应取消。调用结束清除登记，旧租约不能提交结果。进程中断由超时接管。失败时拒绝读取或交付，由调度端区分授权拒绝和依赖异常并限制重试。允许重新读取，处理器必须只做可安全重试的受限处理。
- 使用 [registerFileJobVerification](../../../nodejs/services/ai-api/src/file-job-verify.ts) 在内网 HTTPS Fastify 实例独立装配 POST /internal/ai/file-tasks/{taskId}/verify。只信任受控代理。该操作使用 [FileQa](file-qa.json) 的 FileQa.VerifyTask，经 IAM 核实专机、功能 Assistant.FileQa.VerifyTask 与 QaTask/Read/verify 全局用途，字段为空。与本地未取消记录比对全部实参和有效租约，完全匹配才返回 204。不得挂至公开代理。
- 退出后执行不依赖原登录。受限处理结果由 fileJobSite.result 按新会话主体和每个所选版本的在线 Check 重核。仅供已经授权的个人结果用例使用，不能直接把处理器输出转为页面、模型、下载或 SSE 响应。

## 部署与回退

按 [IAM 绑定](../../iam/authorization/file-qa-jobs.md) 和 [File 配置](../../file/authorization/file-qa-online.md) 分别配置 authority、issuer、file 的固定 HTTPS 根地址与 sourceRevision、targetRevision。站点持有 submit 和 online，任务端持有 worker 和 issue，服务各自使用独立的 clientId、secret、credential。核对端只持有 Assistant 服务执行器凭据、IAM 专机客户端标识和 Assistant 目录版本。默认关闭，不提供共享凭据或通用回退路径。回退先停提交、任务领取及委派绑定，保留未完成记录、防重状态与审计，隔离未升级节点。

## 指定文本等待与恢复

[工单 11](../../../.scratch/ai-file-qa/issues/11-wait-recovery.md)在[文件会话](file-answer.md)显式配置 `fileLaunches.tasks`。传入同租户的 openFileJobs 和独立 submit 凭据。先用迁移身份对启动和任务存储分别运行 migrate。未就绪问题通过 FileQa.Ask 后，IAM 按 FileQa.Run 绑定正式任务。任务号、原有序版本、受保护关系、等待状态和 Run 在 Assistant 同事务提交。按请求编号返回同一 Run。旧文件读取 Worker 与问答 Worker 各自只处理本类任务。

助手应用以 `/api/ai/file-qa` 为前缀。新增用户站点 API 默认关闭，模板见 [FileQa](file-qa.json)。功能取 Assistant. 加操作编码，均限定本人 QaConversation。网关预判后服务根据本人和原版重新核对。GET 会话的 X-Nexus-Actions 控制按钮，不能替代逐次授权。

| 入口 | 操作 | 用途与约束 |
| --- | --- | --- |
| POST /runs/{runId}/commands | FileQa.Steer | Edit / steer。action=steer，非空 text 与 UUID requestId。限等待解析期间，写 text，读 commandId |
| POST /runs/{runId}/commands | FileQa.Cancel | Edit / cancel。仅接受 action=cancel 与 requestId。重复请求返回原 commandId，不能恢复已取消任务 |
| GET /tasks | FileQa.Tasks | Read / tasks。按登记顺序倒序列出本人当前可读的文件任务。每项复核原选择，隐藏失权项，不返回正文、证据或排序字段 |
| POST /tasks/{runId}/ack | FileQa.Ack | Edit / receipt。空请求体，只把本人已完成任务标为已读，可重复确认 |

「立即补充」和「停止任务」分别授权。启用补充前，按当前基线发布完整清单，在网关与服务开放 FileQa.Steer，单独授予 Assistant.FileQa.Steer 及上表字段。部署前对两个存储执行迁移，保留原始提问用于请求去重，站点读写 assistant.file_jobs.steering 中的补充命令和回执，并写入 assistant.file_runs.effective_text。站点与执行器按需读取生效问题，核对端无需新增字段。禁止记录补充正文。新旧执行器不可混跑。

助手按当前可见分支的 Run 轮询、补充和停止。即使同一会话有多个等待任务，从任务列表打开较早分支也只操作该分支。连续更正编号时移除已被替换的更正指令，保留其他条件。补充与取消按本人和 Run 串行校验。同一请求号同参重试返回原 commandId，包括首次响应丢失后已到终态的情形。换参或跨操作复用请求号返回冲突。补充清除旧租约，仍按原版本和任务恢复。模型发送已预留时拒绝新的补充。多次条件按提交顺序合并，单个新报警编号替换旧编号，生效问题总长不超过 8000。历史、任务、检索、模型与重生成使用同一个生效问题。指定文本检索保留型号、指标和其他业务限定，将独立的「更正为 E001」按新编号查证，忽略「仅列出条款」等独立格式指令。模型仍收到这些要求。补充不单独启动问答，不产生新的完成通知。

[执行器](../../../nodejs/services/ai-api/src/file-answer-worker.ts)独立装配 worker、data、issue 三类凭据。使用与站点相同的租户、助手和分享策略。通知仅投递 taskId，执行器启动时和定期以 pending 补查，逐项调用 wake。领取有时间限制的任务租约，按[任务授权](../../iam/authorization/file-qa-jobs.md)重新准入。复核全部资料后才向 Knowledge 统一处理器提交需求或复查已有任务。默认按用户隔离。只有受信策略显式返回同一共享范围才能共享同租户、原版、用途、解析修订与阶段的产物。没有机器索引许可时可用代用户资格解析，不能写入企业索引。回收同范围产物可使用 fileAnswerResource 生成的键。

执行器与站点读取授权响应时限制字节数并拒绝重复字段。IAM 返回匹配的 401 Subject 或 403 Operation 才判定相应权限失效。401 Caller、409 Revision、缺失标识或不完整响应按依赖不可用处理。在线入口返回 503，任务不记录为用户撤权。

解析完成通知可由执行器在取得就绪产物后投递，消息仍只含 taskId。接收时重新领取并复核。投递丢失后由待办补查恢复。进程在提交解析结果前中断时，等租约到期后按原任务重新核权、重新读取选定原版，每次读取使用独立调用号。

任务冻结在原版，与登录会话和 SSE 断开独立。解析等待显示 WaitingForTask，格式错误显示 Failed / processing，[纯扫描 PDF](file-answer.md#原版单页预览) 显示 Failed / unsupported，缺证返回已核验的限制说明。取消清除本任务关系和租约，其他等待者继续。模型外发前持久登记，若结果不明则以 unavailable 结束，不自动重发。核验后的证据、快照和完成状态一次提交。等待、事实片段和终态按水位回放。每个完成 Run 只有一个站内通知，已读状态跨设备保留。退出后取回结果须重新登录，历史、事件和操作重新鉴权。

回退时先停新提交和执行器，保留受限等待记录、外发登记与通知。不得用旧 Worker 恢复新增任务。隔离验证命令见[集成测试](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#等待与恢复)。

## 隔离任务重排

[撤权专项](changes/0094-revocation-t10.md)中仅隔离执行器装配重排接收端。等待任务使用原选择的实际候选，经 Knowledge 的重排接口和 Model 的受限数据策略。每次即将发送时，先用任务关系复核 FileQa.Rerank，再逐版向 File 申请新的 FileRead.Check。任何一版失权、取消或决策不明均不发送，也不自动改用普通问答。推理和发布分别再复核，重排成功不授予后续权限。

常规指定文件问答不注入重排服务，浏览器不能自行开启。停用时移除隔离接收端、执行器允许项和角色功能，按当前清单基线停用该操作，保留审计记录。
