# 0003 按角色及授权组织配置指定版本许可

## 变更背景

[指定文件问答工单 01](../../../../.scratch/ai-file-qa/issues/01-version-grants.md) 要求问答、预览、下载和索引分别授权。依据 [ADR 0004](../../../ai/adr/0004-file-access.md) 和 [ADR 0005](../../../ai/adr/0005-file-grants.md) 单独评审最小只读许可。[原权限草案](0002-defer.md)继续暂缓。

## 变更内容

拟由 File Admin 对指定文件版本查看、授予和撤销许可。File 按本次 [IAM 有效分配](../../../iam/authorization/changes/0145-file-version-decisions.md)与本地许可逐项复核。资格查询不返回内容。

## 变更范围

本轮仅编写 [File 契约草案](../version-grants.draft.yaml)及[联合评审说明](../version-grants-review.md)。人工评审后另行实施 File Admin、WebGateway、File 服务及本地存储、清单、审计和隔离测试。

## 不涉及范围

不直接给个人授权，不实现目录继承、整文件授权、余权分析、跨服务委派、索引读取或实际内容交付。不修改原版本下载与预览，不改既有 ADR 和历史记录，不操作共享环境。

## 影响分析

新增 IAM 公开决策依赖和 File 许可持久化，按实际文件与版本定位，不能以物理内容或文件 ID 许可代替。新操作默认关闭，由独立身份发布并检查角色影响。回退先关闭新入口，保留许可与审计，禁止回退到旧准入放行。

## 最终实施结果

待人工评审。未实施，真实联调 BLOCKED。

草案基于 `dd2ecab5`。Static Analysis 已核对五份文档目录、29 处相对链接、两份 OpenAPI 3.0.3（openapi-spec-validator 0.9.0）、授予请求示例、七项操作的路由及清单映射和两项按钮提示。仅验证评审材料，未运行工程构建或业务测试。
