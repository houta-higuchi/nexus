# 0011 工单 07 模型选择与出站控制

## 变更背景

基线 `146748d` 已验证 Pi 动态工具。[工单 07](../../../../.scratch/ai-assistant/issues/07-model-routing.md) 对应故事 46～48 和 [T08](../tasks.md) 中的出站治理。工具返回后同一执行的资料等级可能变化。

## 变更内容

为受控部署加入按用途、用户选择、能力与载荷策略的路由。每次发送前复核授权、上下文、工具历史和向量空间。必要时重建请求并通知切换，无兼容部署则停止。

## 变更范围

Node.js Model 契约与实现、AI API 的运行时模型端口装配、相关测试、工作区配置、现行文档及本地工单。

## 不涉及范围

不修改 Pi 循环、SSE、正式 HTTP 契约和 ADR。不接入生产模型、真实 IAM 与 File，不实现管理界面、重试、计量、账单或自动学习路由。

## 影响分析

新增工作区包 `@nexus/model-contracts`、`@nexus/model-core`，由宿主绑定，运行时不依赖业务模块。无新增外部依赖。按[规格](0002-spec.md)与工单约定，以以下公开入口验证。

- Unit Test 通过 Model 调用接口观察部署与拒绝，覆盖用途、选择、能力和混合等级，不能证明供应商真实能力。
- Integration Test 以本地受控接收端捕获五类实际请求，检查受限内容、向量空间。通过合成设备 HTTP 入口与真实 Pi 循环验证工具返回后的兼容切换、提示和停止。限隔离样本，不验证生产授权与外部网络。
- Static Analysis 与 Build Verification 检查包边界、类型、文档链接及独立与工作区构建。

## 最终实施结果

按计划完成本票的 T08 范围。使用 Node.js 24.19.0、pnpm 10.33.4，在 `nodejs/` 执行 `pnpm install --frozen-lockfile`，分别对 `@nexus/model-contracts`、`@nexus/model-core`、`@nexus/ai-api` 执行 `pnpm --filter <包名> build`，以及 `pnpm build`、`pnpm typecheck`、`pnpm check:deps`、`pnpm test`。基线加本票共 23 项通过，含新增 5 项 Unit Test、4 项 Integration Test。变更文档本地链接及目录检查通过。

- [路由测试](../../../../nodejs/modules/model/core/test/routing.test.mjs) 重现了外部部署误配等级、配置变化影响已启动会话和携带媒体时未检查视觉能力。修复后混合资料逐项满足策略，修订固定，授权逐次复核，取消后无发送。
- [回环接收端](../../../../nodejs/modules/model/core/test/outbound.test.mjs) 将识别细分为视觉和 OCR。六个用途各发送一次公开和一次受限样本，未获准目标收到受限标记零次。初次向量请求命中旧空间，修复后只有完整空间一致才有请求。
- [宿主集成测试](../../../../nodejs/services/ai-api/test/model.test.mjs) 通过 `POST /probe/agent` 触发 Pi 工具。追加受限结果后，缺少工具能力、协议不一致、窗口不足和停用的部署均未收到请求。宿主先收到切换通知，兼容部署收到同 ID 的调用与结果。无兼容部署时仅首轮出站，宿主收到停止通知。

验证限受控接收端及宿主通知端口。输入窗口按合成环境的序列化字节限制验证，未验证真实供应商 Token 窗口、IAM、生产外发或前端提示。T08 的重试与计量归工单 08。
