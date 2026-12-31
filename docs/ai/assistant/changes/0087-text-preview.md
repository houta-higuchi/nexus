# TXT 与 Markdown 原版行预览

## 变更背景

[工单 15](../../../../.scratch/ai-file-qa/issues/15-text-preview.md)落实[已批准 B 组](../../../ai/assistant/changes/0073-file-qa-approval.md)的同版阅读要求。

## 变更内容与范围

在隔离环境验证真实 SSO、提问后点击引用、问答与预览独立撤权。新增 Assistant 本人 GET /api/ai/file-qa/runs/{runId}/evidence/{evidenceId}/preview 和 File 在线委派 POST /internal/file/files/{fileId}/versions/{versionId}/preview/lines。Knowledge 保留原始行，助手侧边阅读器按获准范围定位。

## 不涉及范围

不开放 PDF、下载、共享索引、企业资料或生产配置，不以原件兜底，不通过未计量的问答交付标题原文。

## 影响分析

沿用现有在线委派。按[联合约定](../../../ai/assistant/file-qa-review.md)分别登记 FileQa.Preview、FileQa.DelegatePreview、FileRead.Lines，默认关闭。仅隔离首次发布按当前基线核对覆盖和角色影响，用户和服务均需 preview 功能、字段和本地版本许可。

## 最终实施结果

按引用生成受控行范围。Markdown 仅在相邻 ATX 标题可可靠定位且范围合规时显示标题，代码块内的伪标题不参与定位。集成基线 f74cb32f 上，隔离环境真实 SSO 和网关、IAM、File、助手联调 1/1 通过。发布 V4 后仍只读原版 TXT 与 Markdown 引用范围。篡改、越界、缺少能力和独立撤权均未交付原文，事实与定位仍按问答授权展示，预览未授予下载。Node 27/27、助手浏览器 6/6、IAM 架构 5/5、.NET 通用架构 183/183，构建、类型、依赖及清单检查通过。
