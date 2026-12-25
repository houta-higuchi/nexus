# 0002 IAM 统一授权与数据权限实施

**进行中** · 2026-12-25 人工批准 P1 至 P9 全部 44 项工单。设计与工单基线为 `49a2c49`，代码基线为 `5448426`。

## 变更背景

[0001 设计记录](0001-authorization.md)保留评审前的交付范围。本次批准按[设计](../design.md)、[OpenAPI 3.0.3](../openapi.yaml) 和[规格](../../../../.scratch/iam-authorization/spec.md)实施，覆盖网关、服务、数据访问和管理端。规格中仅发布文档的限制适用于原发布阶段。各项工程验收仍须独立验证。

## 变更内容

- 沿用现有宿主和分层。在 IAM 新增授权相关表及迁移脚本，按公开协议提供目录、版本及决策能力。网关预判，目标服务独立复核，按本次执行的授权快照控制读写与输出。
- 在相同资源、操作和用途内，先按每份授权的组织边界收窄范围，再合并同一贡献功能的授权并集。AND 组合内对贡献功能取交集，OR 对满足条件的组合取并集。纯准入门槛不授予行权限。强制条件、委派与选中组织只能收窄结果。
- 按资源用途声明字段能力白名单。只合并当前行命中的分支，未列入该用途的字段不得披露或写入。
- 机器凭据沿用 AuthServer。委派证明和任务证明均绑定主体、调用方、受众和用途。任务开始、重试、独立调用或下载时重新鉴权。同次执行鉴权通过后允许完成。
- 只在隔离环境演练存量权限比对、切换、回退与退役。遇到未解释的放行扩大或回退可能恢复已撤权限时停止切换。

## 变更范围

按[阶段与验收矩阵](../tasks.md)推进。每项工单实施前在本目录建立 `01NN-<slug>.md`，沿用工单两位编号和文件名后缀。工单末尾的 `## Comments` 链接对应记录，回填实际结果、偏差和验证证据。

| 阶段 | 工单 | 变更记录编号 |
| --- | --- | --- |
| P1 | [01](../../../../.scratch/iam-authorization/issues/01-publish-manifest.md)、[02](../../../../.scratch/iam-authorization/issues/02-manifest-upgrade.md)、[03](../../../../.scratch/iam-authorization/issues/03-authorization-freshness.md)、[04](../../../../.scratch/iam-authorization/issues/04-metadata-discovery.md) | 0101 至 0104 |
| P2 | [05](../../../../.scratch/iam-authorization/issues/05-gateway-user-list.md)、[06](../../../../.scratch/iam-authorization/issues/06-feature-grants.md)、[07](../../../../.scratch/iam-authorization/issues/07-api-catalog.md)、[08](../../../../.scratch/iam-authorization/issues/08-operation-selector.md)、[09](../../../../.scratch/iam-authorization/issues/09-request-snapshot.md) | 0105 至 0109 |
| P3 | [10](../../../../.scratch/iam-authorization/issues/10-organization-tree.md)、[11](../../../../.scratch/iam-authorization/issues/11-scoped-roles.md)、[12](../../../../.scratch/iam-authorization/issues/12-position-transfer.md)、[13](../../../../.scratch/iam-authorization/issues/13-temporary-grants.md)、[14](../../../../.scratch/iam-authorization/issues/14-administrator-guard.md) | 0110 至 0114 |
| P4 | [15](../../../../.scratch/iam-authorization/issues/15-product-scope.md)、[16](../../../../.scratch/iam-authorization/issues/16-write-boundaries.md)、[17](../../../../.scratch/iam-authorization/issues/17-atomic-batch.md)、[18](../../../../.scratch/iam-authorization/issues/18-protected-queries.md)、[19](../../../../.scratch/iam-authorization/issues/19-integrity-checks.md) | 0115 至 0119 |
| P5 | [20](../../../../.scratch/iam-authorization/issues/20-field-visibility.md)、[21](../../../../.scratch/iam-authorization/issues/21-user-field-updates.md)、[22](../../../../.scratch/iam-authorization/issues/22-derived-fields.md)、[23](../../../../.scratch/iam-authorization/issues/23-export-scope.md) | 0120 至 0123 |
| P6 | [24](../../../../.scratch/iam-authorization/issues/24-rule-builder.md)、[25](../../../../.scratch/iam-authorization/issues/25-project-membership.md)、[26](../../../../.scratch/iam-authorization/issues/26-resource-purposes.md)、[27](../../../../.scratch/iam-authorization/issues/27-mandatory-policies.md)、[28](../../../../.scratch/iam-authorization/issues/28-delegated-admin.md)、[29](../../../../.scratch/iam-authorization/issues/29-privilege-escalation.md)、[30](../../../../.scratch/iam-authorization/issues/30-policy-conformance.md) | 0124 至 0130 |
| P7 | [31](../../../../.scratch/iam-authorization/issues/31-machine-identities.md)、[32](../../../../.scratch/iam-authorization/issues/32-factory-gateway.md)、[33](../../../../.scratch/iam-authorization/issues/33-delegated-calls.md)、[34](../../../../.scratch/iam-authorization/issues/34-task-identity.md)、[35](../../../../.scratch/iam-authorization/issues/35-export-download.md) | 0131 至 0135 |
| P8 | [36](../../../../.scratch/iam-authorization/issues/36-effective-permissions.md)、[37](../../../../.scratch/iam-authorization/issues/37-change-simulation.md)、[38](../../../../.scratch/iam-authorization/issues/38-delegation-audit.md) | 0136 至 0138 |
| P9 | [39](../../../../.scratch/iam-authorization/issues/39-grant-comparison.md)、[40](../../../../.scratch/iam-authorization/issues/40-iam-migration.md)、[41](../../../../.scratch/iam-authorization/issues/41-file-batch.md)、[42](../../../../.scratch/iam-authorization/issues/42-retrieval-scope.md)、[43](../../../../.scratch/iam-authorization/issues/43-file-migration.md)、[44](../../../../.scratch/iam-authorization/issues/44-retire-legacy.md) | 0139 至 0144 |

## 不涉及范围

不连接真实业务库执行验证，不改动真实账号、部署、授权和历史，不进行生产迁移或切换。不新增独立权限微服务、完整多租户、其他语言 SDK 或真实 AI 服务，不发布隔离商品示例。保留 [File 暂缓决定](../../../file/authorization/changes/0002-defer.md)，不代定目录与标签继承、跨目录写入等未决规则。未获规则支持的路径保持关闭。

## 影响分析

IAM 承担新增授权数据、版本和审计的持久化。PostgreSQL 保持权威，Redis 可缓存隔离的版本化结果，RabbitMQ 通知仅加速刷新。网关、业务服务和后台任务依赖公开契约，禁止读取 IAM 内部表或引用其实现。权威状态无法确认时拒绝新执行。IAM Admin 展示与配置权限，服务端约束独立生效。迁移按模块隔离，避免新旧许可合并扩大权限。

## 验证边界

遵循[规格的测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，以真实 WebGateway 外部 HTTP 行为为主，补测发布与决策协议、应用服务直调、内部调用和任务公开入口。仅用隔离数据库验证，检查响应、目标请求数、持久化结果与审计。每期执行对应的 Unit Test、Integration Test、Static Analysis 和 T21 Build Verification，并回归此前交付的行为。必需验收无法归入四类时返回 `needs_input`。真实 Python 工程缺失时对应接入记为 `BLOCKED`，协议向量不能替代。

## 最终实施结果

进行中。已登记人工批准范围及分期验证边界，尚未完成工程验收。本记录随工单集成回填各期验证结果、阻塞项和实际偏差。
