# 指定版本内的编号和中文词法查证

## 变更背景

[联合评审 B 组批准](../../../ai/assistant/changes/0073-file-qa-approval.md)的[工单 13](../../../../.scratch/ai-file-qa/issues/13-lexical-evidence.md)要求从已选版本中查找条款，并在补充邻段前重新核验资格。

## 变更内容与范围

沿用 File Admin、SSO、助手提问及引用入口。Knowledge 在已就绪的指定版本文本内约束完整编号和型号，按关键词和中文词法匹配。AI 在补充同一条目相邻原文前独立请求 FileQa.Expand 并逐版本核对 FileRead.Check。IAM 按[联合约定](../../../ai/assistant/file-qa-review.md)校验受信执行器、用户和用途。

## 不涉及范围

不变更 File API 或许可。不开放向量、混合检索、跨库语义、自动扩围、重排、原文披露或企业资料。不实施多版冲突裁决。

## 影响分析

Assistant / FileQa 的 internal 操作 FileQa.Expand 默认关闭。仅在隔离服务首次发布前单独确认启用，按本人范围授予独立功能和 scope、content 读取许可。复用原站点和在线委派，未获授权停止补全。无新增跨模块依赖。

## 验证与最终实施结果

[Knowledge 指定文本查证](../../../ai/knowledge/retrieval.md#指定版本文本查证)保留原问题，限定同一文件版本内的完整型号、报警编号和中文关键词，按唯一标题补充紧邻且报警码相同的温度条款。缺少依据、多个匹配或只问事故原因时提示缺证。沿用[问答入口](../../../ai/assistant/file-answer.md)的结构化事实与原始行定位。只在需要补全时请求 FileQa.Expand，核对所有原始版本并用新调用编号登记证据。合并第 18 票后保留原文位置及独立 Meter 策略。

首次在[浏览器联调](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileLexicalBrowserTests.cs)复现旧版无法区分型号而缺证。新版本观测到 V3 第 7 行 73℃，受控模型只收到原问题和该条款。相同编号的 BS-90、相同型号的 E002、未选旧版和未授权手册中的 90℃、85℃、67℃、99℃ 均未进入候选、模型和引用。事故原因缺证不调用模型。浏览器早于 SSE 终态发送下一问时可能超时，已等待发送按钮可用。Playwright 在读取撤权响应正文时停滞，改用同页面、同一真实网关请求同时取回状态和正文。

Node 相关测试 25/25、受影响包类型、依赖、清单、Knowledge、AI API 和助手构建通过。在集成基线 113c3b8b 重新构建 IAM 集成工程，FileLexicalBrowserTests 与 IAM 架构 6/6 通过，零跳过。真实 IAM 决策入口在补全前撤回用户 Expand 功能，提问返回 403，正文无 73℃ 且模型未收到新内容。按两次 Expand 请求各自的响应关联编号核对 ApiAllowed 和 ApiDenied。首次联调的测试驱动停滞已用同一浏览器的 HTTP 观察点解决。没有调整授权要求或启用额外检索能力。

本票仅验证已就绪的隔离 TXT 与可核验温度条款，复用现有助手页面。完整 T14 混合检索、真实 T10、正式 T16 和完整 Phase 2 仍须分别验证。
