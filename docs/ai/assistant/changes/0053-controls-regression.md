# 0053 即时补充后排队追问回归

## 变更背景
基线 3202f41。集成验证的 Chrome 控制测试在补充后等待第三问超时，需复现并定位与 [0052](0052-integration-review.md) 重做计划的关系。

## 变更内容与范围
限助手的补充、追问调用路径及相关测试和现行文档。保留浏览器验收断言，追加公开入口回归测试。

## 不涉及范围
不改授权、外部系统、ADR、历史记录或其他功能。

## 影响分析
沿用已有依赖及 [0002](0002-spec.md) 入口。用真实 Chrome、隔离 API 和模型替身观察请求及排队推进，验证旧结果不混入新计划。隔离测试无法证明生产模型表现。

## 最终实施结果
在 apps/ai-assistant 执行 `node --test test/controls.test.mjs`，原版 Chrome 用例在第 49 行等待“等待第三问”满 25 秒超时。新增 HTTP 集成测试在模型发送入口复现。仅选中 A 时，旧实现把“等待会议”和“改为计划”合并为最后一条用户消息，触发受控模型再次等待，首问无法完成。

修正后，助手对所有范围统一保留用户消息边界，按顺序发送修订后的原问题和补充。模型以最后一条补充为当前输入。检索、工具和偏好匹配仍使用修订后的完整问题。更正单个编号时，旧编号从本轮此前的输入移除，旧计划的结果仍然失效。

- Chrome 验证在 apps/ai-assistant 执行 `node --test --test-reporter=tap --test-concurrency=1 test/controls.test.mjs test/chat.test.mjs`，3 项通过。保留原有浏览器断言、等待时间与受控模型。
- Node 在 nodejs 使用专用 `pgvector/pgvector:pg16` 隔离实例，执行 `node --test --test-concurrency=1 --test-isolation=none modules/assistant/core/test/*.test.mjs services/ai-api/test/{assistant,branches,controls,evidence,multi-turn,query,retrieval,stream}.test.mjs`，57 项通过。另执行 `node --test services/ai-api/test/memory.test.mjs`，8 项通过。均无跳过。
- `pnpm check:deps` 通过。按 `...@nexus/assistant-core` 选择助手核心与 API 两个包，串行执行 build、typecheck 通过。已检查两份改动文档的本地链接。
