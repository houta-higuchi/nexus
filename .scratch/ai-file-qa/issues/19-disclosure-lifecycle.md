Status: ready-for-agent
Blocked by: 18

# 19: 跨会话披露记录生命周期

**What to build**

同一租户同一用户读取同一文件版本时跨会话和设备复用披露记录。仅保留必要计量信息，文件版本永久不可恢复后清理。

指定文件问答 · 增量规格用户故事 36～37 · 验收 T15

**责任模块**　AI、File

**原工单关联**　衔接 AI 11、29、31 的删除、分支和撤权场景。计量以本组 18 的规则为准。

**不涉及范围**　不改变会话、长期记忆和审计的其他留存规则，不以退出知识库或进入回收站作为永久删除。

## 验收条件

- [x] Integration Test · 从两个设备并发读取相同及重叠位置，跨会话、分支、重放和服务重启后仍按首次交付计算。不同租户、用户和文件版本不串用。
- [x] Integration Test · 删除普通会话、结束临时会话、撤权再授、回收站还原、重解析及索引重建均不清零。无法可靠映射既有位置时停止新增原文。
- [x] Integration Test · 以 File 权威状态区分暂时不可见和永久不可恢复。只在永久删除且不可恢复后清理对应记录，其他版本不受影响。
- [x] Static Analysis · 披露记录只含租户、用户、文件版本、原文位置和必要计量信息，不额外保存摘录正文、问题或回答。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0091](../../../docs/ai/assistant/changes/0091-disclosure-lifecycle.md)、[IAM 0165](../../../docs/iam/authorization/changes/0165-disclosure-lifecycle.md) 与 [File 0023](../../../docs/file/authorization/changes/0023-disclosure-lifecycle.md)。隔离 PostgreSQL 双连接验证并发相同和重叠位置、跨会话重连、结束临时会话及租户、用户、版本隔离。真实 pgvector 换代与重解析验证分支沿用原位置，映射不明时无原文。真实 SSO、IAM、File 和 Node 联调分别验证本人删除、撤权再授、回收还原、删除事务回滚、不可恢复凭据、专机范围与权限、幂等清理。静态核对账本字段与默认关闭清单。只验收隔离场景，不据此放行企业资料或生产清理。
