# 0115 商品行级自动过滤

## 变更背景

按[工单 15](../../../../.scratch/iam-authorization/issues/15-product-scope.md)和[实施批准](0002-implementation.md)落实 P4。功能和组织授权已能按来源查询，尚不能把角色范围落实到业务查询。

## 变更内容与范围

角色功能设置按资源、操作、用途与贡献功能保存本人、授权组织、子树或全部范围。框架在查询入口执行可翻译的行过滤。测试环境在 IAM 宿主装配独立商品服务，通过真实 WebGateway 和服务分别决策。

## 不涉及范围

不发布商品模块，不改变原 Framework 样例，不接入生产数据库，不扩展到写入、字段规则、任务或其他工单的查询方式。

## 影响分析

复用清单发现、角色功能版本、任职来源和执行快照。在 IAM 角色功能表增加范围配置，原记录默认无数据范围。商品只依赖公开契约与框架，在隔离数据库运行。选中组织仅收窄范围，保留宿主租户边界。

## 已确认测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，先从角色功能管理 HTTP 验证配置与回读，再通过网关 HTTP 验证 T09 分页、聚合、详情与不同用途，T05 功能组合和 T03 双实例变更。T11 检查业务代码与租户隔离，页面测试覆盖配置提交。T21 执行受影响工程构建、专项与架构测试、前端类型检查和构建。不绑定具体 SQL 或内部调用顺序。

## 最终实施结果

实施中。

第一轮保存范围。角色功能 HTTP 先因响应没有 contributions 失败。接入清单贡献项、读写校验、审计及迁移后，以 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore --filter FullyQualifiedName~ProductScopeTests` 复测 1/1 通过。隔离 PostgreSQL 由迁移初始化。DbMigrator 构建 0 警告、0 错误。EF 工具 10.0.10 提示运行时 10.0.11，核对增量及快照仅含角色范围列。
