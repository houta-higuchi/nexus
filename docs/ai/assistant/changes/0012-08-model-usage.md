# 0012 工单 08 模型限额与用量计量

## 变更背景

基线 `56a98ae` 的 [07 模型路由](0011-07-model-routing.md) 逐次检查出站。按[工单 08](../../../../.scratch/ai-assistant/issues/08-model-usage.md)及故事 31、32、61、62，补充 T08 和 T09 的限额、重试与用量记录。

## 变更内容

在 Model 发送边界共享预留与结算，按尝试记录可核对用量，限制重试并保护流式输出和工具结果。

## 变更范围

Node.js Model 契约与实现、AI API 合成装配测试、相关现行文档和工单。

## 不涉及范围

不接真实供应商、IAM 或 File，不改 Pi 循环、会话 HTTP、ADR、财务结算、价格管理界面和自动预算调优。

## 影响分析

不新增外部或工作区依赖。由宿主注入可信执行信息和共享额度，使用隔离合成样本。按[已确认入口](0002-spec.md)和[验收矩阵](../tasks.md)验证。

- Unit Test 通过 ModelSession 调用、受控发送端与用量查询验证并发、预留、取消、核对和超限。仅验证本地调度。
- Integration Test 通过受控发送端及合成设备 HTTP 与 Pi 工具链验证限流、短暂失败、流式中断、逐次计量与幂等。关闭追踪采样，不能证明真实供应商计费或生产遥测接入。
- Static Analysis 和 Build Verification 检查包边界、类型、独立和工作区构建、文档链接与目录。

## 最终实施结果

按计划将可注入的额度与用量记录接入 07 的 `createModelSession` 及宿主 `createAgentModel` 发送路径。原合成样例可沿用无计量调用。实现范围与限制见[现行设计](../../model/design.md)。

- [Unit Test](../../../../nodejs/modules/model/core/test/usage.test.mjs) 通过共享池预留、取消释放、重复结算与冲突拒绝、优先级与排队撤权、请求与 Token 速率、Run 费用及配置快照验证。初版允许配置对象改变已建立会话的 Run 额度，现已在启动时固定。
- Integration Test 在回环 HTTP 注入 429、503，三次后停止。撤权后没有重试出站。[合成设备入口](../../../../nodejs/services/ai-api/test/model-usage.test.mjs) 经 Pi 完成一次工具，下一轮限流重试沿用同一工具结果，模拟接收端展示一段后中断，片段与工具均计一次。
- 关闭追踪采样后，本地日志重新打开并重投结算，两次尝试保留各自的用途、部署、修订、耗时、Token 与费用来源。记录无输入标记。实际费用 12，估算为 5 × 2 + 1 × 5 = 15，单位为同一币种的百万分之一。
- 依赖检查发现 Model 内部类型循环，已将部署与尝试类型移至包内独立文件并维持原公开入口。

在 `nodejs/` 以 Node.js 24.19.0、pnpm 10.33.4 执行 `pnpm install --frozen-lockfile`，基线执行 `pnpm build`。本票按受影响范围分别执行 `pnpm --filter <包名> build`（`@nexus/model-contracts`、`@nexus/model-core`、`@nexus/ai-api`），执行 `pnpm check:deps` 和 `node --test modules/model/contracts/test/*.test.mjs`，按[工作区说明](../../../../nodejs/README.md)以 `OTEL_TRACES_SAMPLER=always_off` 运行 Model 与宿主相关测试。

限本地隔离合成验证。实例间共享依赖同一进程中的同一账本，本地持久化仅供单写入者复现。供应商需在适配器正确标识安全重试、报告用量和约束最高消耗。真实供应商、生产存储与跨实例限额、正式遥测接入及前端提示均未验证。

上述独立构建、依赖检查和 17 项测试均通过（新增 8 项）。变更文档目录、35 处本地链接和暂存差异检查通过。按集成安排，工作区全量回归由合并者执行。

合入集成基线 `f79ec46` 后，复跑 `pnpm --filter @nexus/ai-api build` 与 `OTEL_TRACES_SAMPLER=always_off node --test --test-concurrency=1 services/ai-api/test/model*.test.mjs`，构建与三项宿主测试通过。复查合并后的 37 处本地链接通过。
