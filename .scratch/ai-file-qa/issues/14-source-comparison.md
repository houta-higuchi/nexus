Status: ready-for-agent
Blocked by: 09, 13

# 14: 多文件与多版本比较

**What to build**

用户在同一会话中比较不同手册或同一手册的两个版本，看到条款、适用范围、差异和各自的证据定位。

指定文件问答 · 增量规格用户故事 24 · 验收 T14、T15、R2、R3

**责任模块**　AI、Knowledge、助手前端

**原工单关联**　复用 AI 28 的多依据和冲突处理，衔接 AI 18 的真实选择范围。

**不涉及范围**　不按发布时间擅自决定权威性，不额外检索其他文件，不要求开放整页预览。

## 验收条件

- [x] Integration Test · 同时选择手册 V2、V3 和维修记录 V1，核对各陈述与原始版本和位置的对应。重复选择不重复引用，不因文件同名混淆版本。
- [x] Integration Test · 数值冲突且无法判定适用范围时并列说明，不以新版覆盖旧版。无依据时不得补造结论。
- [x] Integration Test · 比较过程中一项失效，整组选择停止并提示重选。其他版本的证据不能替代该项，已受限的来源不进入模型或结果。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0086](../../../docs/ai/assistant/changes/0086-source-comparison.md) 与 [IAM 0160](../../../docs/iam/authorization/changes/0160-source-comparison.md) 记录本票隔离实施。[真实浏览器联调](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileComparisonBrowserTests.cs)核对手册 V2、V3 与维修记录 V1 的压力条款、适用范围、差异及原始行。重复项只出现一次，事故原因缺证不调用模型。送模前使维修记录失效，整组拒绝，模型没有新输入，页面提示重选。基线 8223ff12，Node 57/57、助手页面 9/9、浏览器与 IAM 架构 6/6，均无跳过。仅验收获准隔离资料的可核验条款。
