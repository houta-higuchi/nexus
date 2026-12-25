# 0028 工单 24 知识库范围管理

## 变更背景

[工单 24](../../../../.scratch/ai-assistant/issues/24-knowledge-scope.md) 基线 d4d208c。[工单 18](0022-18-file-launch.md) 真实联调仍为 BLOCKED。按 [ADR 0002](../../adr/0002-evidence.md) 仅装配隔离合成资料。

## 变更内容

实现按 ID 的来源规则、显式加入与排除、多来源成员和版本选择。由受信配置限定用户和助手可见知识库。提交消息保存实际选库并限制可用版本。

## 变更范围

Knowledge 模块、Assistant 的范围及宿主装配、助手合成演示、相关公开契约与测试。按[已确认的入口](0002-spec.md)，Integration Test 从受控配置与管理读取核对成员、来源和版本，从助手 API 和浏览器核对选择、恢复及隔离。仅证明合成环境行为。

## 不涉及范围

不修改 File、IAM 或真实管理后台，不自动建索引，不实现增量同步、检索排序、问答证据及真实授权。

## 影响分析

AI API 通过 workspace:* 引用与工单 19 共用的 @nexus/knowledge-core 公开入口，不引入外部依赖。Assistant 通过宿主注入的端口获取允许范围，默认无知识库。未配置真实站点接入。

## 最终实施结果

基线 d4d208c，合并工单 19 后同步至 4609449。实际复用工单 19 的公开包和宿主依赖声明，没有重复新增依赖。本票加入[按 ID 计算成员与按版本授权](../../../../nodejs/modules/knowledge/core/src/membership.ts)、[成员查询](../../knowledge/openapi.yaml)、[选库界面](../../../../apps/ai-assistant/README.md)和会话集成。全局以本次获准的 ID 集合保存。首版只对完整单租户合成快照重算。选中包含设备手册 v3 的库时复用已核验的合成问答与原文定位。其余演示库仅提供成员范围，未实现通用文档问答。

### 复现

在 nodejs 使用 Node.js 24.19.0、pnpm 10.33.4。构建与测试涵盖 Knowledge、Assistant 和 AI API，前端命令在 apps/ai-assistant 根目录执行。

```sh
pnpm install --frozen-lockfile
scope24() {
  pnpm -r --workspace-concurrency=1 --filter '...@nexus/knowledge-core' --filter '...@nexus/assistant-core' --fail-if-no-match run "$@"
}
scope24 build
node --test --test-concurrency=1 modules/knowledge/core/test/membership.test.mjs services/ai-api/test/knowledge-scope.test.mjs
pnpm check:deps
scope24 typecheck
scope24 test
cd ../apps/ai-assistant
pnpm install --frozen-lockfile
pnpm typecheck
pnpm build
node --test --test-concurrency=1 test/*.test.mjs
```

- Unit Test 与 Integration Test 新增 6 项通过。管理读取验证交并减、多个关联及各版本策略。助手 API 验证可见性、单库多库与全局、收窄后历史隔离、临时与生成物排除、撤权拒绝及引用定位。
- Build Verification 和 Static Analysis 通过。三个 Node 包独立构建、类型、依赖检查及全部 54 项测试通过。前端类型检查及构建通过。合并 19 后首次 pnpm test 有一个定位器同时匹配同名选项与复选框，改用复选框角色选择后串行重跑 4 项浏览器测试全部通过。改动 Markdown 的本地链接、目录和 OpenAPI YAML 解析及内部引用检查通过。
- 真实 T10、T11 联调仍为 **BLOCKED**。工单 17 和 18 所需的 IAM 委派、File 逐版本授权、附件及启动契约尚未接入。当前结果不覆盖这些能力，也不能证明 T12 的增量对账与等待。
