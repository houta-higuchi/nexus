Status: ready-for-agent
Blocked by: 10

# 20: 真实 SSO 下重新生成与重新分析

**What to build**

会话所有者能在真实登录下重新组织原回答。助手复核获准的同版依据并创建新证据标识，原依据失效时提示重新分析。

指定文件问答 · 增量规格用户故事 32～33、35 · 验收 T06、T15、R3

**责任模块**　AI、助手前端、IAM、File

**原工单关联**　补齐 AI 29 的真实 SSO 正向复用。沿用 AI 12、19 的分支和证据归属规则。

**不涉及范围**　不复用旧结论，不扩大个人提问权限或额外开放设备工具。无摘录许可时只验事实和定位。

## 验收条件

- [x] Integration Test · 对真实服务中的隔离手册 V3 重新生成，重开后原分支保留，新分支引用同一原版、使用新的执行与证据标识。无重复内容检索、计算或外部副作用。
- [x] Integration Test · 无依据、版本不适用或许可失效时不得用旧内容重生成。重新分析须由用户明确确认范围后重新核权取数。
- [x] Integration Test · 尝试跨会话父节点、替换证据、夹带新范围或切换账号均拒绝。检查用户、服务及任务授权不因派生请求而扩大。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0092](../../../docs/ai/assistant/changes/0092-regeneration.md)、[IAM 0166](../../../docs/iam/authorization/changes/0166-regeneration.md)。[真实浏览器联调](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileRegenerationBrowserTests.cs) 1/1 通过。SSO 登录后选 V3，发布 V4 后重生成并重开，两个分支在同一提问下分别保留不同执行与证据，第 4 行按原位置计量。IAM 操作、模型出站及审计证明无重复正文读取、工具或检索。错引用只出缺证，重新分析取消不提交，确认后重新核验 V3。另测同参重试、异参冲突、越权字段、跨会话、换账号、回收、网关与直调撤权，均未扩大访问。仅覆盖获批的隔离文本。
