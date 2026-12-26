# 0103 跨实例授权失效

## 变更背景

[工单 03](../../../../.scratch/iam-authorization/issues/03-authorization-freshness.md)按[实施批准](0002-implementation.md)落实 P1 的权威版本与授权通知。现有 IAM 每次直接查询角色授权。引入跨请求复用后仍须保证下一次独立执行能看到已提交的变更。

## 变更内容与范围

IAM 现有应用准入及功能授权通过 PostgreSQL 同步维护分配、角色和应用版本，按主体、应用与版本隔离 Redis 授权缓存，事务性记录待发通知。以增量迁移、IAM 模块及宿主装配、集成测试和说明交付。

## 不涉及范围

不调整网关会话、路由、目录升级、数据策略、组织范围算法、岗位与临时授权，不连接共享库，不改变外部管理接口或前端。

## 影响分析

沿用 IAM PostgreSQL 作为权威库。ABP Identity 和 PermissionManagement 各自有写入上下文，在数据库事务内统一更新版本和待发通知。Redis 授权空间与会话存储分离。RabbitMQ 通知只加速刷新，消息和授权缓存均不能独立授予权限。无跨业务模块实现依赖。IAM API 宿主按配置加载 Volo.Abp.EventBus.RabbitMQ 10.7.1。测试工程引入 RabbitMQ.Client 7.1.2 观察独立队列。部署与回退见[策略说明](../policy-engine.md#p1-应用与角色授权)。

## 已确认测试边界

遵循[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)与工单验收。T03 在隔离库和缓存上通过真实 IAM 双实例、管理操作及本地授权契约检查热缓存撤权、主体与应用隔离和依赖故障。通过事务、迁移与通知出口验证回滚不产生生效事件和消息中断时的行为。网关会话故障沿用现有真实 WebGateway HTTP 验收。T21 执行 .NET 构建、专项与架构检查，完整回归在集成分支运行。

## 最终实施结果

已在批准范围内实施并验证。授权缓存只复用单租户直接用户角色的授权名称，不影响会话和其他来源的独立鉴权。变更通知按对象合并至最新版本，审计仍保留各次实际变更。本工单选用停用消息代理验证失效时点，另以真实 RabbitMQ 验证提交与回滚后的通知。未实施通知重排试验。没有范围调整。

### 验证过程

- 在工单基线执行 `Application_status_and_subject_are_checked_on_each_independent_decisionAsync`，Desk 停用后直接授权契约仍返回 `Desk.Access`。将应用启用状态与有效用户检查纳入角色授权查询后，复测通过。启用 Desk 时其他用户不能进入，停用后原用户的 IAM 授权保持有效。
- `Warm_grants_follow_shared_role_and_assignment_changes_without_a_brokerAsync` 首轮夹具设置了零次连接重试，在读取独立 Redis 指标前建连失败。修正夹具重试和超时配置后继续验证。
- 独立 Redis 的监测连接需要允许 INFO。仅在测试监测连接启用后，原实现报告预热后没有命中。加入版本化查询和缓存后，该用例通过。两名用户均失去共享角色已撤的用户管理许可。保留独立角色的用户仍能查看角色，取消独立角色后失去该项许可。热缓存下临时移走权威版本表，管理接口返回 503。恢复版本表并停掉授权 Redis 后，审计查询成功，再次撤权后返回 403。测试未启用消息代理。
- `Only_committed_changes_are_delivered_after_the_broker_returnsAsync` 初次在等待消息时超时。补齐 PostgreSQL 事务内待发标记、ABP RabbitMQ 发送和宿主调度后，通过隔离 RabbitMQ 队列收到已提交的 RoleChanged 事件，未出现先前数据库写入后回滚的角色。核对租户、事件标识、对象、版本及时间。
- 使用 EF 工具 10.0.10 生成 [AuthorizationFreshness 迁移](../../../../aspnet-core/modules/iam/src/Nexus.Iam.EntityFrameworkCore/Migrations/20261225053041_AuthorizationFreshness.cs)及双向脚本，运行时版本 10.0.11，工具提示版本差异。本迁移只增加数据库版本表、索引、函数和触发器，未修改实体快照。在无外部网络的临时 PostgreSQL 16 容器内，以 `psql -v ON_ERROR_STOP=1` 依次执行至 OrganizationTree 的基线、升级、回退和重新升级脚本，全部成功。

### 验证命令

在 `aspnet-core/` 执行。合入 `e204faf` 后，构建 0 警告、0 错误，架构检查 158/158，IAM Domain 15/15、Application 20/20、EntityFrameworkCore 5/5。迁移模型与快照一致。IAM 集成专项 14/14，无跳过，包括网关决策、角色跨实例回归、站点原有效 Cookie 在会话 Redis 停机后返回 503。全量集成在集成分支统一执行。新增和修改的 Markdown 相对路径及 `git diff --cached --check` 均通过。

```sh
unset Audit__RetentionDays
export DOTNET_PROCESSOR_COUNT=2
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx -m:1 --no-restore
dotnet test test/Nexus.Architecture.Tests -m:1 --no-build
dotnet test modules/iam/test/Nexus.Iam.Domain.Tests -m:1 --no-build
dotnet test modules/iam/test/Nexus.Iam.Application.Tests -m:1 --no-build
dotnet test modules/iam/test/Nexus.Iam.EntityFrameworkCore.Tests -m:1 --no-build
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-build --filter 'FullyQualifiedName~IntegrationTests.Authorization|FullyQualifiedName~SiteSessionTests|FullyQualifiedName~GatewayAuthorizationTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Another_instance_observes|FullyQualifiedName~Effective_grants_require_access'
```
