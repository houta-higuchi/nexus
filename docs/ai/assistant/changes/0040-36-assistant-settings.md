# 0040 助手与提示词发布

## 变更背景

基线 `79ab877` 已合入工单 10 与 33。[工单 36](../../../../.scratch/ai-assistant/issues/36-assistant-settings.md) 需要把固定助手目录与模型指令接入可管理的发布修订。

## 变更内容

管理端按权限维护助手草稿、提示词、准入及模型范围。通过合成模型测试后发布，支持回滚、停用和审计。会话固定助手，下一次提问绑定有效配置，受控调用前复核停用。

## 变更范围

Assistant Core、AI API 两套入口、AI Admin、合成装配、相关测试和文档。

## 不涉及范围

跨助手迁移、自动改写生产提示词、模型路由管理、技能包、工具策略和真实 IAM。

## 影响分析

复用现有包及 Pi、Model 装配，不新增依赖。在单进程内显式共享助手配置，沿用合成权限和隔离数据，不能证明集群同步或生产部署。

## 验证设计

按[已确认入口](0002-spec.md)及 [T19](../tasks.md) 逐项验证。Integration Test 从 AI Admin 浏览器、管理 HTTP 检查权限、草稿、发布与审计，从个人会话 HTTP、SSE 和受控模型及工具检查绑定版本与停用。合成样本不证明实际模型效果或真实身份授权。Static Analysis 与 Build Verification 覆盖类型、依赖、构建、链接和契约。

## 最终实施结果

通过 [Assistant Core](../../../../nodejs/modules/assistant/core/src/releases.ts) 共享助手版本、并发修订和脱敏审计。[管理接口](../admin.yaml)使用已隔离的合成执行器测试草稿。[独立管理页](../../../../apps/ai-admin/src/views/assistants/index.vue)支持创建、编辑、测试、发布、回滚、停用及查询历史。准入支持所有助手用户及维修组，模型使用既有合成部署选项。管理端仍受 1024 字节请求限制。

按[工单复现命令](../../../../.scratch/ai-assistant/issues/36-assistant-settings.md)在 Node.js 24.19.0、pnpm 10.33.4 下完成冻结安装。测试先后暴露缺失的管理入口、目录未接入发布、浏览器缺少编辑入口和等待任务丢失绑定。快进到工单 20 的 `6003713` 后，文件续答最初只携带固定证据要求，现同时保留绑定指令与证据要求。临时 PostgreSQL 16 使用专用回环 Docker 实例。Assistant Core、AI API 独立构建、类型、依赖方向和 45 项测试通过。AI Admin 类型、构建和 Chrome 集成测试通过。链接和 OpenAPI 引用检查通过。

真实 IAM 接入 **BLOCKED**，缺少应用注册与受信凭据。版本、草稿和审计仅保存在共享的单进程目录。启用持久读取任务时须显式共享同一实例，重启丢失配置时拒绝恢复旧绑定。

合入工单 11 的 `c5343c8` 后，检查点同时保留会话顺序、更新时间和助手版本。执行 `node node_modules/typescript/bin/tsc -b modules/assistant/core services/ai-api`、`node scripts/check-deps.mjs` 及 `node --test --test-concurrency=1 --test-isolation=none modules/assistant/core/test/*.test.mjs services/ai-api/test/{assistant-releases,assistant,library,tasks,file-reads,admin}.test.mjs`，30 项通过。按[联调步骤](../../../../apps/ai-admin/README.md)用随机端口启动两个 BFF，分别登录后由管理端停用通用助手，个人端重新获取目录时已移除该助手。
