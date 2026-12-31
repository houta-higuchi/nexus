Status: ready-for-agent
Blocked by: 03, 05

# 09: 请求快照与撤权时点

**What to build**

在热目录下让网关和目标服务分别确认权限，同一服务执行内复用授权快照。可控地复现撤权发生在不同阶段的结果。

阶段 P2 · 规格用户故事 56、57、60、61 · 验收 T06、T21

**不涉及范围**　不引入提交前撤权复核，不冻结业务数据，不处理队列中的任务。

## 验收条件

- [x] Integration Test · T06　通过公开决策接口计数，普通请求网关及服务各一次决策。隔离服务执行 30 次数据访问不会增加 IAM 调用次数。
- [x] Integration Test · T06　在网关通过后、服务鉴权前撤权，目标服务拒绝操作。服务已通过后再撤权，本次写入可提交，下一独立请求拒绝。
- [x] Integration Test · T06　请求异常、取消、并发与后续请求不会继承上一次的主体或用途，缓存命中不能替代新请求的权威检查。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 · [0109 变更与验证记录](../../../docs/iam/authorization/changes/0109-request-snapshot.md)。已同步集成基线 `9ed467d`，使用隔离 PostgreSQL、Redis 和真实 WebGateway、AuthServer、IAM API。
- T06 · [网关计数与目录冲突](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GatewayAuthorizationTests.cs)和[请求快照](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/RequestSnapshotTests.cs)验证普通热请求不重取目录，同次 30 次列表读取只需网关、目标服务各一次决策。
- T06 · 服务鉴权前撤权返回 403，服务鉴权后撤权本次写入返回 204，再次请求返回 403。管理员独立查询确认仅中间一次写入生效。并发切换主体、操作以及异常和取消后恢复执行均未继承已退出的快照。
- T21 · 解决方案构建 0 个警告、0 个错误，通用架构 158/158，框架 Application 5/5，IAM Application 20/20，IAM 集成专项 12/12，未跳过用例。本工单无前端变更。
