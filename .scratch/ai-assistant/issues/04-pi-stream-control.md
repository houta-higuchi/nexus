Status: ready-for-agent
Blocked by: 02

# 04: Pi 流式交互控制

**What to build**

断线续订、补充、排队和取消只产生一个终态。

Phase 0 · 规格用户故事 22、23、24、27、28、80 · 验收 T04

**不涉及范围**　正式会话界面及跨进程任务恢复。

## 验收条件

- [x] Integration Test · 从最小宿主订阅 SSE，中途断开后按序号续订。重复事件不重复展示，游标过期时按快照水位恢复。
- [x] Integration Test · 在工具调用中立即补充条件并排入两条追问，检查下一个安全边界采用新条件，排队问题按提交顺序独立执行。
- [x] Integration Test · 令停止、模型结束和迟到工具结果竞态到达，只有一个终态，已取消请求不再触发新调用。

## 实施约束

实施前登记变更，遵守仓库的模块边界和验证规范。仅用隔离合成资料。记录环境版本、复现输入、实际观测、失败条件及推荐路径。原型结果不能替代生产验收。

## Comments

基线 `146748d`，见[变更与验证记录](../../../docs/ai/assistant/changes/0008-04-stream.md)。在 [nodejs/](../../../nodejs/README.md) 运行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/probe-contracts build
pnpm --filter @nexus/probe-core build
pnpm --filter @nexus/agent-runtime build
pnpm --filter @nexus/ai-api build
node --test services/ai-api/test/stream.test.mjs
pnpm build && pnpm typecheck && pnpm check:deps && pnpm test
```

七项新增 Integration Test 通过。合成 E001 在工具执行时接收补充并依次启动两个独立追问。重叠重播不重复展示，窗口过期先取水位 7 的快照再接收 8。模型、工具和设备查询端口均收到取消，迟到回调不产生第二个终态，并发提交和独立追问不受影响。T04 本地验证无阻塞。只覆盖单进程受控状态和进度，真实授权、正式界面和跨进程验证不在本票内。
