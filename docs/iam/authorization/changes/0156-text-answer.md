# 指定版本文本提问与核验

## 变更背景

[联合评审批准](../../../ai/assistant/changes/0073-file-qa-approval.md)的 B 组[第 10 票](../../../../.scratch/ai-file-qa/issues/10-text-answer.md)在真实启动后需要针对已就绪的隔离文本核验事实与定位。

## 变更内容与范围

按[评审约定](../../../ai/assistant/file-qa-review.md)增加 FileQa 本人提问、快照、事件和引用入口，分别授权受控解析、取证、检索、模型和发布。限定有序原版。复用 PostgreSQL、Knowledge 统一解析、Model 外发策略、在线委派与证据簿。助手显示事实和行号。

## 不涉及范围

不增加 File 接口，不接入企业资料或生产环境。不涉及未就绪文件的等待恢复、多选入口、共享索引、摘录、重生成、预览及下载。

## 影响分析

Assistant 与 IAM 沿用公开契约。FileQa 新操作默认关闭，隔离发布时独立启用并授予本人功能和字段。FileRead.Check、Metadata、Content 逐版核对用户与在线端资格。以真实 SSO 及 HTTP、SSE、模型输入、快照验证授权、篡改和撤权，执行受影响工程静态检查和构建。

## 最终实施结果

网关预判 Ask、RunRead、Events、Evidence。受信 site 执行器逐项复核本人操作和 Parse、Retrieve、Tool、Model、Publish。Ask 和 Publish 的 Create 字段按清单单独授予写权限。FileRead 沿用已批准的委派和版本范围，无新增 File 路由。发布和配置见[在线授权](../file-qa-online.md#指定版问答)。

IAM 集成工程构建、清单静态校验、架构测试 5/5 通过。[隔离浏览器](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileAnswerBrowserTests.cs) 1/1 通过。两位实际登录用户能访问本人会话，跨用户历史、快照、回放和依据均为 404，无版本或内容。撤回 Ask 后网关 403 且请求未到达服务，直接调用独立拒绝。撤回在线服务后原用户直调快照和回放均拒绝。首次复验中直调夹具沿用了跨用户探针凭据，已补充原用户撤回前的准入对照并重跑。其余证据与隔离限制见[Assistant 记录](../../../ai/assistant/changes/0082-text-answer.md)。
