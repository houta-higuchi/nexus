Status: ready-for-agent
Blocked by: 18, 20

# 21: 历史、派生内容与回放撤权

**What to build**

用户失去问答许可后，历史、派生回答、缓存和回放均按当前资格裁剪。仅丧失预览资格时继续显示获准的问答信息。

指定文件问答 · 增量规格用户故事 31～33、39～40 · 验收 T10、T15、R0

**责任模块**　AI、助手前端、File

**原工单关联**　对应 AI 31，复用 AI 11、12、29 的历史、分支、重生成及回放用例。

**不涉及范围**　不追溯删除历史审计，不用清空所有会话替代逐来源授权。

## 验收条件

- [x] Integration Test · 先成功生成、重新生成并预热引用与搜索，再撤回来源。检查原分支、派生回答、标题、搜索、摘要、快照、引用及 SSE 重连无受限标记。
- [x] Integration Test · 不能安全分离时隐藏相关结果。无依赖的获准回答仍可访问。跨账号复用缓存、授权故障及伪造执行标识均不能放行。
- [x] Integration Test · 有效依据重生成时相同原文位置不重复扣减，撤权后不能通过新分支、旧标识或回放取得原文。仅撤销预览不应抹去合法的事实回答。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0093](../../../docs/ai/assistant/changes/0093-revoked-history.md)、[IAM 0167](../../../docs/iam/authorization/changes/0167-revoked-history.md)。[真实 SSO 联调](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileHistoryBrowserTests.cs) 1/1、IAM 架构 5/5、Node 59/59 和助手浏览器 18/18 均通过。隔离手册 V3 的原执行与重生成使用独立证据，按同一位置重复交付。窄用户、伪造执行引用、授权中断、撤回搜索过滤权均无越权交付。单撤预览仍能答 75℃。撤回 qa 后原分支、派生摘要与搜索、快照、引用、旧提交重试、新派生及回放均未返回受限内容，另一份手册仍可答 73℃。仅验收本票，后续按[隔离夹具与命令](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#文件历史与回放撤权)复验。
