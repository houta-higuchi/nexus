Status: ready-for-agent
Blocked by: 02

# 09: 设备查询工具接入

**What to build**

部署登记合成工具，越权拒绝，纯设备查询不访问知识库。

Phase 1 · 规格用户故事 49、52、55、67 · 验收 T07

**不涉及范围**　设备采集系统、真实生产判定规则和业务写入。

## 验收条件

- [x] Integration Test · 相同版本部署两次仍只登记一份定义。通过受控配置启用后，合成设备查询返回时间范围、记录和规则依据，Knowledge 调用数为零。
- [x] Unit Test · 无效 Schema 参数、越界设备范围、已停用或超预算的调用均被拒绝，不能从模型参数提取执行身份。
- [x] Integration Test · 空集合、部分成功、超时和结果未知可区分。部分成功说明缺失数量，未知结果不自动重放。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `94fea29`，见[实施记录](../../../docs/ai/assistant/changes/0013-09-device-query.md)与[工具接入说明](../../../docs/ai/tool/design.md)。在 [nodejs/](../../../nodejs/README.md) 执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/tool-core build
pnpm --filter @nexus/ai-api build
pnpm build
pnpm typecheck
pnpm check:deps
pnpm test
```

冻结安装、独立与工作区构建、类型、依赖检查和全量测试通过。[工具包 8 项测试](../../../nodejs/modules/tool/core/test/device.test.mjs)通过。Pi 发现设备和手册两个工具，仅调用设备，得到 E001 的 75℃ 与 76℃，按固定规则只有后者超限。非法参数、身份夹带、越权、停用和超预算均未进入业务。空集合和缺两条的部分成功可区分，超时取消信号已传递，未知结果没有自动重放。

仅验证进程内受控合成链路。生产判定、真实权限、持久恢复不在本票范围。T07 的会话与手册组合留给工单 15。
