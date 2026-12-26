# 0146 实施 File 指定版本的逐份分配决策

## 变更背景

用户已明确回复「批准 01，按评审稿实施并验证」。基于 `0ecb6559` 的[评审稿](../../../file/authorization/version-grants-review.md)、[决策契约](../file-version-decisions.draft.yaml)和[工单 01](../../../../.scratch/ai-file-qa/issues/01-version-grants.md)实施。

## 变更内容与变更范围

IAM 对七项新操作校验清单、执行器与真实主体，在网关预判并为 File 服务返回逐份分配。新增时核验目标。登记审计，补测试与文档。

## 不涉及范围

不增加跨服务委派、机器内容读取、任务和角色同步，不改动既有 File 授权范围，不发布到共享环境。

## 影响分析

单独新增受保护服务决策接口，File 仅按已批准的公开 HTTP 契约依赖 IAM。独立发布身份，七项新入口默认关闭，角色、行、字段和机器种类需显式配置。

## 验证范围

按已批准工单和增量规格的测试决策，测试公开判定接口、网关、实际服务、管理界面，查询回读与审计检查副作用。受影响工程构建及架构分析。

## 最终实施结果

实施中，待验证。

### 首发和启用

[清单模板](../../../file/authorization/version-grants.json)默认七项均关闭。经[发布检查](../registration.md)及 [ManifestUpgrade](../../../../aspnet-core/modules/iam/src/Nexus.Iam.Domain/Manifests/Policies/ManifestUpgrade.cs) 确认，模块已发布为 disabled 后不能直接通过升级重开；管理员撤销停用只会恢复清单声明。因此隔离验收在该模块首次发布前逐项显式选择启用，绑定当前应用基线，由受限发布者提交完整版本。没有配置角色和数据范围时仍拒绝。生产不做发布或切换。

### 先行测试

- Static Analysis 首次核对缺失 version-grants.json。新增后，按 IAM Manifest 模式检查七项默认关闭的清单，逐项核对路由、方法、业务操作及唯一贡献功能。
- 真实 IAM 决策端点初次返回 404，预期无执行器凭据返回 401。
