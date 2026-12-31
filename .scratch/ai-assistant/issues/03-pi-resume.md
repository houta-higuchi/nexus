Status: ready-for-agent
Blocked by: 02

# 03: Pi 断点恢复

**What to build**

同批两次读取，一次等待，重启后只补未完成项。

Phase 0 · 规格用户故事 25、29、30、80 · 验收 T03

**不涉及范围**　生产任务服务、第二套循环或重做结果未知的写操作。

## 验收条件

- [x] Integration Test · 同一轮发起两次读取，第一项完成、第二项等待。丢弃原 Agent 后用检查点新建实例，按原调用 ID 和顺序补齐，第一项仅执行一次。
- [x] Integration Test · 分别在等待登记前、落盘后、完成通知后中断，注入提前、丢失和重复通知。对账后只恢复一次，等待期间模型请求数不变。
- [x] Integration Test · 两个恢复者竞争时仅有效租约能提交。若 Agent 类不能续接，对照同一输入验证 Pi 底层循环接口并保留失败证据。

## 实施约束

实施前登记变更，遵守仓库的模块边界和验证规范。仅用隔离合成资料。记录环境版本、复现输入、实际观测、失败条件及推荐路径。原型结果不能替代生产验收。

## Comments

基线 `924a731`，实现时快进至 `ca0c751` 复用 04 的受控 Agent。见[变更记录](../../../docs/ai/assistant/changes/0007-03-pi-resume.md)。在 [Node.js 工作区](../../../nodejs/README.md) 执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/agent-runtime build
node --test packages/agent-runtime/test/resume.test.mjs
pnpm --filter @nexus/ai-api build
pnpm build
pnpm typecheck
pnpm check:deps
pnpm test
```

7 项恢复集成测试通过。合成 E001 同批读取 V2、V3，重启后发送的结果保持 z、a 次序，V2 只执行一次。三个进程中断点和提前、漏发、重复通知均只接续一轮，等待期间没有模型请求。两个数据库连接竞争时，失租者的迟到答复提交失败。建议保留 Agent 类，按完整结果继续，未触发底层循环对照条件。T03 原型无外部阻塞，仅验证本地合成任务和模型。
