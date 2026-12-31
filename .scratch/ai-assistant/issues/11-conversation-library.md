Status: ready-for-agent
Blocked by: 10

# 11: 个人会话管理

**What to build**

搜索、重命名、置顶、归档和删除仅影响本人。

Phase 1 · 规格用户故事 18 · 验收 T06

**不涉及范围**　团队共享、管理员代读与跨助手迁移。

## 验收条件

- [x] Integration Test · 创建多条会话，自动标题、重命名、标题与正文搜索、置顶和归档在刷新后保持正确。
- [x] Integration Test · 按留存策略删除后，原会话从列表与搜索退出，旧链接不再显示已删除内容。
- [x] Integration Test · 两个用户使用相同关键词时，列表、搜索片段与直接按标识访问都只返回本人有权查看的内容。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `6792f526`。[实施与复现](../../../docs/ai/assistant/changes/0015-11-conversation-library.md)记录三项 T06 合成验收。按[持久演示](../../../nodejs/README.md)配置隔离 PostgreSQL 16 并构建 API。在 `nodejs/` 执行 `node --test services/ai-api/test/library.test.mjs`，5 项通过。在 `apps/ai-assistant/` 执行 `node --test test/library.test.mjs`，两人通过合成 BFF 在桌面与手机宽度登录，验证搜索和刷新后管理、删除与旧链接隔离。合成会话采用删除时零留存。真实 IAM、File 授权与生产留存联调 BLOCKED。

基线 `efe66a10`。[T06 验收与复现](../../../docs/ai/assistant/changes/0060-t06.md)两个普通用户通过真实 SSO 登录，在同一关键词下只看到本人标题与片段。本人可置顶、改名、归档和删除，另一人读写均为 404。仅验证隔离合成数据。
