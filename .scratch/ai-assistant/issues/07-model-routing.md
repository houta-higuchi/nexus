Status: ready-for-agent
Blocked by: 02

# 07: 模型选择与出站控制

**What to build**

按用途和资料等级选择部署，受限内容不外发。

Phase 1 · 规格用户故事 46、47、48 · 验收 T08

**不涉及范围**　后台配置界面、账单和自动学习路由。

## 验收条件

- [x] Unit Test · 对指定用途、模型能力及混合等级载荷取最严格的适用策略，未分类内容不得发往外部部署。
- [x] Integration Test · 用合成资料覆盖推理、摘要、向量化、重排和识别入口，捕获实际请求，受限标记在未获准目标中出现次数为零。
- [x] Integration Test · 下一轮工具返回受限内容时先重建输入并告知兼容切换，缺少获准部署时停止。向量请求不能改用不兼容索引空间。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `146748d`。在 `nodejs/` 按[工作区说明](../../../nodejs/README.md)冻结安装和构建后，运行 `pnpm --filter @nexus/model-contracts test`、`pnpm --filter @nexus/model-core test`、`pnpm --filter @nexus/ai-api test`。工作区构建、类型、依赖与测试通过。合成样本六种用途的未获准目标收到受限标记零次，Pi 工具追加受限结果后先提示再切换或停止，拒绝不兼容向量空间。无本票阻塞。真实权限与生产模型未接入，通知验证至宿主。详见[实施记录](../../../docs/ai/assistant/changes/0011-07-model-routing.md)。
