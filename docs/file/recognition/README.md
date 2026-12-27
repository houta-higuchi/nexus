# 文件智能识别与治理 · File Recognition

**五阶段尚未验收，新增对外契约待评审。** 本地已集成[存量来源保护与范围标签](domain-model.md)、[标签定义、文件名草稿与版本试运行](recognition-schemes.md)和[只读归档预演](governance.md)。[隔离验证记录](changes/0010-integration.md)列出各项证据与限制。

File 接受没有标签或只带部分标签的上传。上传成功只说明文件已保存、必要任务已登记。以下示例描述目标流程，当前上传不会触发智能识别或自动落标。

[隔离环境部署与恢复](deployment.md)说明五项 File 迁移的执行条件和回退限制。

## 一份报告如何归档

设备上传 `WO001_SN001_检测报告.pdf`，没有传标签。假设工厂范围已获确认，方案要求产品条码有两项独立证据。

| 时点 | 用户看到什么 | 系统如何处理 |
| --- | --- | --- |
| 上传成功 | 可以打开文件，识别排队中 | 手动目录关联保留。无任何目录关联时可在未归档文件中找到 |
| 文件名匹配 | 生产文件、检测报告和工单已通过各自校验，条码待核实 | 可先按工单归档。仅从名称读到 SN001 不满足条码策略 |
| 正文与二维码核验 | 两项证据均指向成品 SN001 | 正式绑定条码，按工厂和条码规则关联到 /生产资料/上海工厂/SN001 |
| 出现矛盾 | 若二维码指向 SN002，展示冲突及依据 | 不凭猜测新增条码关联。其他独立结果仍可用 |
| 未命中任何方案 | 获准探索时，操作员看到方案草稿和关联样例 | **批准前不写任何探索标签**。批准后按每个文件自己的证据和当前授权回填 |

第一阶段可用可信来源和确定性规则验证不依赖正文的场景。上表的正文和二维码需第二阶段相应能力通过验证。示例编码、路径和策略不构成全局默认值。

## 阅读路径

| 需要了解 | 文档 |
| --- | --- |
| 决策、边界与建设顺序 | [十轮决策](requirements.md) · [五阶段路线图](tasks.md) · [变更记录](changes/0001-design.md) |
| 系统怎样协作 | [总体设计](design.md) · [领域模型](domain-model.md) · [File 术语](../GLOSSARY.md) |
| 管理员如何配置与纠错 | [识别方案与工作台](recognition-schemes.md) · [业务补全](enrichment.md) · [资产治理](governance.md) |
| 评审接入与质量 | [授权与留存](authorization.md) · [质量评测](evaluation.md) · [OpenAPI 评审草案](openapi.yaml) |
| 可编辑图源 | [模块架构](../../excalidraw/file-recognition.excalidraw) · [识别与审核流程](../../excalidraw/file-recognition-flow.excalidraw) |

现行行为见[上传](../upload/design.md)、[标签与归档](../organization/design.md)、[版本许可](../authorization/version-grants.md)及 [AI 隔离验收范围](../../ai/assistant/tasks.md)。现行上传契约尚不接受本设计中的 recognition 字段。
