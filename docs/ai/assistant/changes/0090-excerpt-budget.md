# 指定版本原文摘录与首次披露

## 变更背景

依[批准记录](../../../ai/assistant/changes/0073-file-qa-approval.md) C 组落实[第 18 票](../../../../.scratch/ai-file-qa/issues/18-excerpt-budget.md)。问答许可只允许支持核验事实的短摘录。

## 变更内容与变更范围

助手在已核验文本基础上按版本、原文位置和可见全文限制摘录。答复正文、引用、快照、历史与 SSE 各次交付复核并去重。IAM 与助手按[联合约定](../../../ai/assistant/file-qa-review.md)增加默认关闭的 FileQa.Meter，以及 Evidence 的 excerpt 字段。更新隔离装配与助手展示。

## 不涉及范围

不变更 File、预览或下载许可。不开放企业资料、OCR、整页原文或逐行复刻。删除、重建及永久删除清理由第 19 票衔接。仅验证隔离环境。

## 影响分析

复用现有可信用户与原版本核验、Assistant PostgreSQL 及公开跨栈契约。仅本人已获许可的用途可用。新内部功能不默认授予，发布前复查完整清单基线、覆盖、执行器与逐字段授权。按规格以计量用例验证额度边界，以 PostgreSQL 并发验证首次披露和未交付，以真实隔离 SSO 验证交付、回放与拒绝，执行静态检查与构建。

## 最终实施结果

已按[摘录说明](../file-answer.md#原文摘录)实施。仅在明确配置后，首次发送已核验 TXT 原句才按可见位置预占。账本与会话解耦，确认发送时合并，未发释放，状态不明时冻结。正文与引用同源，前端不重复展示。未改变获批范围。未提供整页、预览或下载，也未验收第 19 票生命周期。

- Unit Test 与 Integration Test 通过。Assistant 核心 27/27，含三项[额度与可见位置](../../../../nodejs/modules/assistant/core/test/excerpt.test.mjs)及三项[隔离 PostgreSQL](../../../../nodejs/modules/assistant/core/test/disclosure.test.mjs)。3000 字符允许 300 个位置，历史 280 再取 50 且重叠 30 后只允许重复位置。双连接预占、释放、重复确认、异常断开及映射不明均按预期。启动与 API 回归 5/5，助手文件问答浏览器 3/3。
- [真实隔离浏览器](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileDisclosureBrowserTests.cs) 1/1，IAM 架构 5/5，零跳过。首次运行遇到 Playwright 无法序列化 JsonElement，改传双 ID 字符串后重跑。132 字符手册的 13 字额度未被跳过的 E002 帧占用，E001 原句可在 SSE、快照、历史、引用与刷新后复核。E002 只交付事实，撤销 Meter 后无原文。
- Static Analysis 及 Build Verification 通过。Node 依赖、受影响包类型与构建、助手类型与构建、IAM 清单及集成工程构建已核对。File Admin、IAM Admin、SSO 沿用第 11 票工作树的同基线静态产物。仅限批准的隔离测试资料。
