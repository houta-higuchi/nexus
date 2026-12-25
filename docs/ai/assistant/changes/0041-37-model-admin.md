# 37 模型管理

## 变更背景

基线 `75000a9` 已有[路由](0011-07-model-routing.md)、[计量](0012-08-model-usage.md)和独立管理入口。[工单 37](../../../../.scratch/ai-assistant/issues/37-model-admin.md) 对应 T19 中的模型策略发布与核对。

## 变更内容

在 AI Admin 配置受信部署、用途路由、资源池、限额与计价，测试后发布，支持回滚、停用、审计和核对每次尝试。个人会话按已发布配置筛选允许选择的模型并执行。

## 变更范围

Model Core、Assistant Core、AI API、AI Admin、合成装配、测试、契约和相关文档。

## 不涉及范围

不接入生产身份、真实供应商和密钥，不做财务账单、自动训练、跨实例调度或绕过数据策略的降级。不修改 ADR。

## 影响分析

沿用已有工作区依赖和 Model 契约。采用同进程共享的受信合成目录和账本。按[已确认测试入口](0002-spec.md)及 [T19](../tasks.md) 验证。

- Integration Test 通过 AI Admin 浏览器、管理 HTTP 核验配置、能力测试、发布、回滚、变更追溯、停用、授权及密钥隔离。合成 BFF 不能证明真实 IAM 接入。
- Integration Test 通过会话目录、提交、事件、受控模型出站和管理用量验证模型选项、用途、策略、限流、价格版本及历史。仅覆盖隔离样本与单进程。
- Static Analysis 与 Build Verification 检查类型、依赖、独立构建、文档及契约。

## 最终实施结果

按[工单复现命令](../../../../.scratch/ai-assistant/issues/37-model-admin.md)验证通过本票合成范围。未新增运行依赖。

- [Model](../../../../nodejs/modules/model/core/src/management.ts) 使用受信服务目录和固定能力上线版本，按修订校验草稿、发布、回滚与独立停用。初始测试显示会话仍列出已移除的快速模式，已将实际发送和目录接入同一配置。向量化与重排使用发布路由并再次检查检索适配器授权。停用原先未约束探测，现探测与会话均受限。
- [管理接口](../../model/openapi.yaml) 和 [AI Admin](../../../../apps/ai-admin/src/views/models/index.vue) 支持逐次计量核对。两次 100 输入和 10 输出按 5 与 7 的单价分别估算为 570，回滚至 1 与 2 的单价后新尝试为 120，旧明细不变。共享并发位按交互优先调度。
- Node.js 冻结安装、三个受影响包独立构建、类型、依赖方向检查通过，127 项通过，26 项跳过。AI Admin 冻结安装、类型、生产构建与两项 Chrome 测试通过。Markdown 路径与 OpenAPI 引用核对通过。
- 真实 IAM 与供应商 **BLOCKED**，缺少正式准入和服务绑定。其他用例因未配置专用 PostgreSQL 与隔离计算镜像跳过。仅验证受信合成目录、单进程账本和回环身份。没有接入真实凭据、生产持久化或财务系统。

合入集成基线 `84b2e20` 后，保留个人记忆在发送前的复核，在异步读取偏好后再次检查部署。于 nodejs/ 执行 `node node_modules/typescript/bin/tsc -b services/ai-api`、`node scripts/check-deps.mjs`、`OTEL_TRACES_SAMPLER=always_off node --test --test-concurrency=1 --test-isolation=none services/ai-api/test/{model*,memory,assistant,temperature-analysis,retrieval}.test.mjs`，38 项通过，独立 Runner 镜像用例跳过。于 apps/ai-admin/ 重跑 `node --test test/models.test.mjs` 通过。复核 145 处本地 Markdown 链接与 109 处 OpenAPI 引用。
