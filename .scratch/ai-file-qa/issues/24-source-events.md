Status: ready-for-agent
Blocked by: 05

# 24: File 可靠变更通知与增量同步

**What to build**

File 可靠保存业务变更和待发事件，通过 RabbitMQ 通知 Knowledge。消费者用获准的索引机器身份重读受影响对象或范围的权威元数据，按修订更新成员。

独立来源同步 · 增量规格用户故事 41 · 验收 T12 来源同步专项

**责任模块**　File、Knowledge、IAM

**原工单关联**　补齐 AI 25 的 File 事件与权威重读。沿用 AI 24 的来源规则及现有合成消费端。

**不涉及范围**　不广播原文或未获准的标识，不转发 IAM 全量授权，不以通知授权。独立于指定文件问答放行。

## 验收条件

- [x] Integration Test · 真实隔离 File 依次创建、追加版本、改名、改标签、变更目录关联与子树、删除还原和调整资源许可，核对获准来源的成员变化。事务回滚不产生已生效变更。
- [x] Integration Test · 模拟消息服务中断、发布方重启、重复消费和乱序到达。恢复后已提交变更能送达，旧修订不覆盖新状态，失败可重试。
- [x] Integration Test · 检查事件只含事件标识、可信租户、获准对象或范围标识、变化类型和来源修订号。伪造来源、越权重读或跨租户访问被拒。
- [x] Integration Test · 延迟或阻断通知后撤销索引或用户许可，下一次独立操作仍按权威当前授权拒绝。用户指定文件问答不继承机器许可。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[File 通知](../../../docs/file/authorization/changes/0010-source-events.md)、[IAM 机器授权](../../../docs/iam/authorization/changes/0152-source-events.md)和[Knowledge 消费](../../../docs/ai/assistant/changes/0077-source-events.md)记录实现和复验。NEXUS_NODE_FILE_ACCESS=1 的隔离 SourceEventTests 与 IAM 架构检查共 6/6 通过，Knowledge 回归 30/30。核对九类事件、事务回滚、发布中断与宿主重启、错误路由及租户拒收、撤权后独立拒绝、重投、重复与乱序、目录和标签成员以及不可见的新版本。仅限隔离单租户范围。启动、修订缺口、定期对账及检索暂停留给 [25](25-source-reconciliation.md)，不作为完整 T12 或生产放行。
