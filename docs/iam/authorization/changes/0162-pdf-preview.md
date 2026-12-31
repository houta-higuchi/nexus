# PDF 同版问答和单页预览

## 变更背景

按[工单 16](../../../../.scratch/ai-file-qa/issues/16-pdf-preview.md)与[批准 B 组](../../../ai/assistant/changes/0073-file-qa-approval.md)补齐文字层 PDF 的真实查证。

## 变更内容与范围

复用真实 SSO、File Admin、等待与恢复、已采纳证据和 GET /api/ai/file-qa/runs/{runId}/evidence/{evidenceId}/preview。Knowledge 只解析可靠文字，助手按覆盖范围答复。File 增加 POST /internal/file/files/{fileId}/versions/{versionId}/preview/page，按原版渲染单页 PNG，助手按可信区域高亮。

## 不涉及范围

不开放 OCR、原件兜底、下载、企业资料或生产发布。不改变已批准的协议或其他格式的授权范围。

## 影响分析

按[联合契约](../../../ai/assistant/file-qa-review.md)扩展 FileQa.Preview 的 pageImage 字段及在线 FileQa.DelegatePreview 绑定，新增默认关闭的 FileRead.Page、PreviewPage 和 preview 用途。仅在隔离首发按基线核对应用、用户、在线机器、字段、操作、版本许可和角色影响。File 与 Knowledge 使用已有 PyMuPDF 本地进程的独立受限模式，缺少配置时拒绝。任务身份不授予预览。

## 最终实施结果

委派在线主体与用户分别需要 PreviewPage、pageImage 和原版 preview 许可。签发及 File 目标复核按 FileQa.DelegatePreview、FileRead.Page、preview 与同一调用链核对，拒绝也有审计。签发后替换版本和页码、借用他人证据、错配执行或追加会话参数都未获得授权外内容。撤销在线主体预览功能后网关与直调均拒绝交付页图，原定位仍按问答范围返回。再撤销用户的助手预览入口后网关拦截，目标到达数不变。

基线 e07e0be8 通过[隔离 PDF 联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FilePdfBrowserTests.cs)、[文本预览回归](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FilePreviewBrowserTests.cs)及 IAM 架构测试，合计 7/7。使用真实 SSO、网关、IAM、File 与助手，资料和模型部署均为隔离夹具。解析进程 8/8（含 PDF 零 OCR），Node 定向测试 31/31，三方 OpenAPI、权限清单、依赖、类型与构建检查通过。

同步工单 21 至 46fa9f58 后，Node 定向测试 31/31、助手页面 16/16、IAM 架构 5/5、.NET 通用架构 183/183。受影响工程构建、类型、依赖与清单检查通过。真实登录联调结果来自 e07e0be8，不代表企业资料、完整 T10、T16 或生产已放行。
