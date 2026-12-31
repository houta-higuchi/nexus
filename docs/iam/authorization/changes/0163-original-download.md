# 同版原件下载独立授权

## 变更背景

[工单 17](../../../../.scratch/ai-file-qa/issues/17-original-download.md)落实[已批准 B 组](../../../ai/assistant/changes/0073-file-qa-approval.md)的同版下载要求。

## 变更内容与范围

在隔离环境接入本人引用 GET /api/ai/file-qa/runs/{runId}/evidence/{evidenceId}/download 和在线委派 GET /internal/file/files/{fileId}/versions/{versionId}/download。用真实 SSO、网关和目标服务分别核验固定版、拒绝、故障和撤权。

## 不涉及范围

不开放企业资料、生产配置或存储地址。问答、预览、索引、任务均不附赠下载资格。

## 影响分析

沿用[联合约定](../../../ai/assistant/file-qa-review.md)的独立 FileQa.Download、FileQa.DelegateDownload、FileRead.Download 和 download 用途。清单默认关闭。仅隔离测试在首次发布前逐项核准，独立发布者按当前基线发布完整版本，用户和在线服务都需对应功能、字段和版本许可。

## 最终实施结果

基线 504c5d4f 的隔离环境通过[下载联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileDownloadBrowserTests.cs)和 IAM 架构测试，共 6/6。真实登录后下载 V3，发布 V4 后经网关和直调仍取得完整 V3。跨人借用、查询参数替换、签发后替换文件或版本、目标鉴权故障均未泄漏附件。两跳间撤销机器下载功能后复核拒绝，恢复成功后再经 File 管理入口撤销用户下载许可，旧会话、直调和新登录请求均拒绝。单独撤销助手入口时网关拒绝且目标零到达。两跳授权与拒绝审计符合预期。

按隔离问答支持范围设置 16 MiB 上限，完整校验附件后才对外写入下载头。Node 29/29、下载按钮专项 1/1、.NET 通用架构 183/183，三方 OpenAPI、权限清单、依赖、类型和构建校验通过。完整 T10、T16 与生产开放不在本票结论中。
