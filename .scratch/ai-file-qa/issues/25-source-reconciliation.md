Status: ready-for-agent
Blocked by: 24

# 25: 来源修订与完整对账

**What to build**

启动、检测到修订缺口和定期检查时，Knowledge 在索引机器获准范围内完成对账。状态不完整时暂停受影响检索，同时保留实时核权的指定文件读取。

独立来源同步 · 增量规格用户故事 42～44 · 验收 T12 来源同步专项

**责任模块**　File、Knowledge、AI

**原工单关联**　补齐 AI 25 的真实 T12 对账。沿用 AI 24 的成员范围，区别于 AI 40 的统计清单。

**不涉及范围**　不把普通分页当作稳定清单，不开放全量统计，不阻塞本组 23 的独立验收。

## 验收条件

- [x] Integration Test · 从真实 File 按获准范围核对来源修订与完整元数据。模拟首次启动、漏发删除、漏发还原和修订缺口，定期对账后成员与权威状态一致。
- [x] Integration Test · 制造缺页、分页期间换版、资源许可变化或重读失败。受影响检索暂停，不能将缺页解释为删除，也不能发布混合修订的成员。重新核对完整后才恢复。
- [x] Integration Test · 对账期间直接通过 File 实时核验仍获准的指定版本，确认可继续读取。未获准版本不得被检索或伪装为当前版。
- [x] Integration Test · 删除或失去最后许可后不再检索旧来源，还原时按现有规则重新判定。不能仅凭退出成员集合认定原版永久删除。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Knowledge 完整对账](../../../docs/ai/assistant/changes/0080-source-reconciliation.md)、[File 范围验证](../../../docs/file/authorization/changes/0012-source-reconciliation.md)、[IAM 独立授权](../../../docs/iam/authorization/changes/0154-source-reconciliation.md)。NEXUS_NODE_FILE_ACCESS=1 隔离来源与 IAM 架构联调共 6/6，通用架构检查 183/183，Knowledge 30/30，无跳过。真实 File 中 101 个获准文件覆盖两页，验证首次、漏发删除与还原、修订缺口、第二页不可用、页间换版、末页后收窄名称权限、重试恢复和逐版授权。仅验收单租户隔离 T12 来源同步专项。指定文件问答、企业检索、全量结论和生产部署仍需各自验收。
