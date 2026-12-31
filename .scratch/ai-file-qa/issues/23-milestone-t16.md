Status: ready-for-agent
Blocked by: 12, 14, 16, 19, 22

# 23: T16 指定文件问答正式验收

**What to build**

使用真实 SSO、IAM、File 和隔离手册，从 File Admin 进入助手并核验 V3 第 32 页。把浏览器、File、受控模型和事件关联到同一执行，给出指定文件问答的可复验结论。

指定文件问答 · 增量规格用户故事 9～33、39～40、44 · 验收 T16、R4

**责任模块**　File Admin、助手前端、IAM、File、AI、Knowledge、任务执行器

**原工单关联**　对应 AI 32。汇合 AI 17、18、20、29、31 的真实验证。原 AI 25 的完整对账、30 的附件和 40 的稳定清单独立验收。

**不涉及范围**　不宣告完整 Phase 2 通过，不将来源同步、私有附件和全量统计提前开放，不执行生产切换。

## 验收条件

- [x] Integration Test · 准备不同值的 V2、V3，V3 第 32 页含 E001 的 75℃ 与 E002 的 85℃，另有相似度更高的无权资料。用户仅选 V3，等待期间模型无轮询，出站无越权材料。
- [x] Integration Test · 断开 SSE、重启 Worker、发布 V4、重复并发唤醒。恢复同一 Run，核对一次 75℃ 回答、一次完成通知、唯一终态，点击原版引用定位 V3 第 32 页。凭执行及证据标识关联 File、模型和浏览器记录。
- [x] Integration Test · 追问未记载的事故原因得到缺证提示。另询最新在新会话等待并采用 V4。交付前若有 V5 则停止并提示重查，未获准的当前版本不泄漏。
- [x] Integration Test · 分别在等待中与已答后撤权，复核原文、派生结果、回放和下载。R4 覆盖补充、取消、丢失与重复通知、并发恢复和重连，检查调用次数和持久终态，取消任务不重启。
- [x] Integration Test · 复核真实 T10、适用 T11～T15、原 AI 29 在真实 SSO 下成功重生成及跨分支计量。首批 PDF、TXT、Markdown 分别验证，未通过的用途、格式及私有附件入口保持关闭。
- [x] Static Analysis · 核对各项自动化证据、运行基线和未开放范围。完整混合检索与知识库同步单列，任何必需场景缺失均不得判为通过。
- [x] Build Verification · 按各受影响工程的标准命令完成构建验证，记录结果并关联对应自动化回归。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0095](../../../docs/ai/assistant/changes/0095-milestone-t16.md)、[等待补充 0097](../../../docs/ai/assistant/changes/0097-file-steer.md)、[IAM 0169](../../../docs/iam/authorization/changes/0169-file-qa-steer.md)与[真实联调命令](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#指定文件问答-t16-与-r4)。db749d1e 加本票改动，按任务、调用、决策、Run 及证据标识确认重投只交付一次 V3 第 32 页的 75℃。缺证、最新 V4、交付前 V5、不可见当前版、两阶段撤权、补充、取消、漏发和重连通过。两条主回归与七项专项共 9/9，架构 183/183 和 5/5。Node 349/349 含 9 次换库复验，助手 35/35，页区 8/8，构建、清单及部署计划通过。原 AI 工单勾选保留。仅限获准文字层 PDF、TXT、Markdown 与隔离资料，完整 Phase 2 和生产仍未开放。
