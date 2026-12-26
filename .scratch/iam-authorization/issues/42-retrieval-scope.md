Status: ready-for-agent
Blocked by: 18, 25, 33

# 42: 知识检索权限契约验证

**What to build**

用合成文档和可控检索结果验证统一授权协议可限制候选、重排、上下文、缓存和引用。通过隔离场景区分索引服务与问答用户。

阶段 P9 · 规格用户故事 53、67 · 验收 T19、T21

**不涉及范围**　不建设真实 Python 服务，不调用真实模型，不将模拟结果当作其他语言 SDK 已接入。

## 验收条件

- [x] Integration Test · T19　让未授权文档具有最高相似度，验证它不能进入候选、重排、模型输入、答案或引用。用户提交文档 ID 只能继续缩小范围。
- [x] Integration Test · T19　以宽许可用户预热缓存，再换窄许可用户或撤销项目关系，旧索引和旧缓存不能让受限片段重新出现。
- [x] Integration Test · T19　独立索引服务的权限不能补足用户权限。关系提供者不可确认时不返回受限内容，真实 Python 验收缺工程时另记 BLOCKED。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-26 · [0142 变更与验证记录](../../../docs/iam/authorization/changes/0142-retrieval-scope.md)和[检索专项](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Products/RetrievalScopeTests.cs)。独立机器经 AuthServer 和 IAM 获准建立固定索引，不能以服务身份问答。真实 WebGateway 验证高相似度越权文档、指定 ID 收窄、宽窄用户缓存、项目撤权、字段收窄与提供者失效，覆盖候选至引用。
- 同步 `401a9af` 后重建成功，保留 PositionApiTests.cs:67 既有 CS8604。检索、项目关系、缓存与宿主架构 10/10，通用架构 176/176，OpenAPI 及索引清单通过。未执行全量回归。真实 Python 接入单列 `BLOCKED`，当前工作树缺少 `fast-api/knowledgebase/` 工程。
