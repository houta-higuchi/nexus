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

已按[计量接入](../file-qa-online.md#原文计量)登记默认关闭的 FileQa.Meter。限定 Assistant 的 site 执行器、实际用户、本人 Disclosure 和 positions、count 的逐字段读写。Evidence 的 excerpt 单独核对 plain。网关无 Meter 路由。无 File 与生产配置改动。

[真实隔离浏览器](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileDisclosureBrowserTests.cs) 1/1，IAM 架构 5/5，零跳过。首次测试因 Playwright 参数类型失败，改传双 ID 字符串后复验。撤销 Meter 后正文、引用、历史与 SSE 均无原文，获准事实仍可见。清单静态检查和 IAM 集成工程构建通过。详见[Assistant 0090](../../../ai/assistant/changes/0090-excerpt-budget.md)。
