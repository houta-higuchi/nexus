Status: ready-for-agent
Blocked by: 01

# 02: Pi 动态工具与上下文

**What to build**

替换工具与上下文后，下一轮用新能力完成查询。

Phase 0 · 规格用户故事 49、55、79、80 · 验收 T02

**不涉及范围**　持久恢复、管理后台和真实设备接入。

## 验收条件

- [x] Integration Test · 用受控模型驱动 Pi Agent 从最小宿主选择新登记的设备工具，核对输入 Schema、实际调用、结果和流式回答顺序。
- [x] Integration Test · 同一 Run 下一轮改变上下文和工具集合，捕获出站请求，确认新增能力可见、移除能力消失、先前的请求与结果仍成对。
- [x] Integration Test · 注入参数不合法或刚被停用的调用，业务端调用数为零，记录 Agent 类接入限制。

## 实施约束

实施前登记变更，遵守仓库的模块边界和验证规范。仅用隔离合成资料。记录环境版本、复现输入、实际观测、失败条件及推荐路径。原型结果不能替代生产验收。

## Comments

基线 `ba2d35c`，见[实施记录](../../../docs/ai/assistant/changes/0006-02-pi.md)。在 [nodejs/](../../../nodejs/README.md) 执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/agent-runtime build
pnpm --filter @nexus/ai-api build
pnpm build
pnpm typecheck
pnpm test
```

工作区构建含依赖检查，类型检查和 14 项测试通过。新增 4 项覆盖 E001 合成设备查询和分片输出、同一 Run 切换工具与上下文、非法编号、决策后停用。后两项业务调用均为零。建议保留 Pi Agent 类，每轮同步更新模型声明和实际工具，执行前复核。仅验证进程内受控模型。
