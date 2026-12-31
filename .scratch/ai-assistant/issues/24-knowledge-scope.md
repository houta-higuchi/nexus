Status: ready-for-agent
Blocked by: 18

# 24: 知识库范围管理

**What to build**

配置来源、排除和多重关联，选择授权库并查看成员。

Phase 2 · 规格用户故事 5、33、34、35 · 验收 T11、T12

**不涉及范围**　修改 File 目录规则、默认全库索引和正式管理后台建设。

## 验收条件

- [x] Integration Test · 通过受控配置组合目录子树、标签、类型、显式文件和排除项，核对规则内交集、跨规则并集和最终成员。
- [x] Integration Test · 同一文件来自两个目录和标签，移除一个来源后仍保留有效关联，最后来源消失才退出。区分固定、当前和正式版本。
- [x] Integration Test · 用户可选择获准的单库、多库或全局范围。无权库的名称不泄漏，临时文件与 AI 生成物不自动入库。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 d4d208c，复验时已同步工单 19（4609449）。[变更与复现步骤](../../../docs/ai/assistant/changes/0028-24-knowledge-scope.md)。

- 在 nodejs 构建后运行 `node --test --test-concurrency=1 modules/knowledge/core/test/membership.test.mjs services/ai-api/test/knowledge-scope.test.mjs`。6 项通过，覆盖受控配置与管理端读取、用户范围及越权、历史与回放、授权版本引用。手册 v3 的 E001 引用定位第 3 行，退出当前成员后不可读取。
- 三个受影响的 Node 包构建、类型、依赖及 54 项测试通过。apps/ai-assistant 类型和构建通过，在应用根目录执行 `node --test --test-concurrency=1 test/*.test.mjs`，4 项通过。
- 以上勾选仅指工单 24 隔离合成范围。T10、T11 的真实委派、File 逐版本授权、附件和受信启动联调仍为 **BLOCKED**。T12 增量、对账与等待验收另跟踪。
