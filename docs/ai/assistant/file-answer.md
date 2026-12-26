# 指定文本版本问答

[可信启动](file-launch.md)后，已就绪的隔离 TXT 可以按报警编号核验温度上限。问题如「E001 的温度上限是多少？」。答复标出实际获准的版本和原始行号。没有可靠条款时提示缺证。只有可独立核验的事实与结构位置可见，问答不返回标题原文、逐行摘录、预览或下载。

## 发布与授权

按[联合约定](file-qa-review.md)和[接入指南](../../iam/authorization/integration.md)核对完整 [FileQa 模板](file-qa.json)的当前基线、覆盖及角色影响。新增操作默认关闭，隔离首次发布前由独立发布者选定启用范围。已部署的旧版本须先隔离，不能用升级绕过既有停用状态。站点、目标服务和使用者须分别获准，不能用应用准入替代用途和字段授权。

助手用户站点以 `/api/ai/file-qa` 为前缀。各行均使用同名 API 和 operation，功能为 Assistant. 加操作编码，资源为本人 QaConversation。用户登录后经网关预判，服务再按实参独立复核，拒绝其他人的会话或执行。

| 入口 | 操作 | 用途 |
| --- | --- | --- |
| GET /conversations/{conversationId} | FileQa.Read | 复核选择与历史，响应头 X-Nexus-Actions 给出逗号分隔的提示，实际操作重新鉴权 |
| POST /conversations/{conversationId}/messages | FileQa.Ask | intent 为 ask，新增、编辑或追问，scope 只接受与持久绑定完全一致的 selectedOnly 和有序双 ID |
| GET /runs/{runId} | FileQa.RunRead | 仅已核验的执行快照 |
| GET /runs/{runId}/events | FileQa.Events | 从 Last-Event-ID 之后回放已核验片段和终态 |
| GET /runs/{runId}/evidence/{evidenceId} | FileQa.Evidence | 仅返回本次采纳的证据标识、版本双 ID、原始起止行号 |

受信 site 执行器还须在 Operations 中登记 internal 的 FileQa.Parse、FileQa.Tool、FileQa.Retrieve、FileQa.Model、FileQa.Publish，各自的功能和用途等于操作全名。核对本人 self、写入及可读字段。用户和 online 服务角色按[在线委派](../../iam/authorization/file-qa-online.md)分别取得 FileRead.Metadata、FileRead.Check 和 FileRead.Content 及对应版本的 qa 授权。每次来源复核均使用新证明。

## 装配与数据

对启动存储调用 migrate 后，以最小权限运行。在 createAssistantApp 的 fileLaunches 下显式注入 answers，提供 Knowledge 的 processing.get 和 Model 的受信路由、部署、授权与发送配置。默认不启用。隔离[测试宿主](../../../nodejs/services/ai-api/test/file-launch.mjs)在兑换后用受控 prepare 向 Knowledge 的统一处理器登记已授权输入，实际从 File 取得 UTF-8 文本，保留空行。使用租户、用户、用途、策略、原版双 ID 和解析器修订隔离。未写共享索引。提问只读取已就绪结果，不从模型或用户接受候选。未就绪时停止，等待恢复另行实施。

每轮在当前执行登记真实调用、解析修订、原始行、内容指纹和证据。问题和最小候选均以 Restricted 进入 Model。出站前再查当前授权。部署不适用时停止，不切换到普通模型。数字、单位和证据归属一致才向用户交付结构化事实。原始陈述和未采纳证据不进入快照与回放。

本人会话按 requestId 防重，成功重试返回原 Run，同编号异参冲突。PostgreSQL 的 assistant.file_runs 保留受限提问、执行快照和已采纳证据。运行中并发重试遇到占用返回冲突。进程中断遗留的未发布占用不自动重跑。排障时先核对原执行状态，避免重复调用。回退先关闭新增入口并停止模型发送，保留受保护记录。仅适用于隔离验证，参见[复验命令](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定文本版本问答)。
