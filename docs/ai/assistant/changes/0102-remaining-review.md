# 0102 私有附件与稳定清单联合评审准备

## 变更背景

以 `ai-assistant-resume-integration` 的 `537d90d9` 为基线。[0073](0073-file-qa-approval.md) 明确排除两项能力。[0099](0099-integration.md) 的指定文件问答和来源同步不能证明[原 30](../../../../.scratch/ai-assistant/issues/30-private-attachments.md) 的私有创建与到期隔离，也不能证明[原 40](../../../../.scratch/ai-assistant/issues/40-stable-manifest.md) 的截止点冻结。

## 变更内容与变更范围

助手功能文档变更。仅在 `docs/ai/assistant/` 新增本记录及 [联合评审稿](../remaining-review.md)，向人工分别提交 A 私有附件、B 稳定清单的隔离样本方案。说明待批契约、期限、授权、拒绝、清理与自动验收条件。

## 不涉及范围

不变更已生效的设计、公开契约、清单、权限、配置、实现、工单、历史记录或 ADR。不接入企业资料，不开通入口，不部署。两组均未批准。

## 影响分析

本次无运行时影响或新增依赖。后续方案需 File 提供私有附件生命周期或稳定清单，IAM 提供逐用途委派与数据授权，Assistant 和 Knowledge 分别落实范围与交付检查。各组独立提交最小公开契约与隔离实施范围供批准，提供方实施前另行登记。不改变[原 30](0034-30-private-attachments.md) 和[原 40](0044-40-stable-manifest.md) 的已有验收范围。

## 最终实施结果

已起草两组可独立决定的隔离方案。A 建议合成 TXT 自 File 成功提交起保留 24 小时，B 建议合成 CSV 的清单自 File 截止点起有效 15 分钟。两组均待人工决定，真实联调仍为 BLOCKED。

Static Analysis 核对两份新增文档的目录、30 处本地链接（含 3 个锚点）、3 张表格列数、差异范围与空白，均通过。仅修改文档，未运行工程构建或业务测试。
