# 0059 AI 站点授权与个人会话复审

## 变更背景

基线 `79c6b770`。复审发现 Personal.Ask 可能承接未登记的用途，AI 用户授权响应未完整约束，真实 SSO 双标签重试缺少证据。

## 变更内容与范围

在 AI API 限定 IAM 普通提问和模型工具范围，统一两站点的路由提取，约束会话和决策响应大小。在 BFF 与服务核对无数据计划的用户决策字段。同步测试命名、复验说明与工单。

## 不涉及范围

不新增路由、操作、发布、授权、外部依赖或部署，不改已批准 ADR 与 IAM 规则。历史管理、资料检索和任务入口保持关闭。真实 File 契约仍 BLOCKED。

## 影响分析

复用现有个人和目录清单、IAM 协议与受信执行器，无新增依赖。仅隔离站点接受已核准的用户用途，协议失配拒绝服务，合成演示保留原有能力。

## 验证设计

沿用已确认的公开入口。Integration Test 在 NestJS HTTP 与网关验证异常授权响应，在真实回环 SSO 用第二标签重试同参和异参、经网关与直调拒绝未开放操作并读取会话确认没有额外 Run。Static Analysis 与 Build Verification 覆盖受影响项目及文档。隔离模型和个人会话证据不能证明完整 T06、生产或 File 链路。

## 最终实施结果

[个人站点](../sso.md)保持五个入口，[管理站点](../../tool/design.md#phase-3-只读能力目录)保持目录只读。清单的版本、操作、功能、资源用途与部署脚本均未变。网关按站点装配已核准的修订配置键，服务从 Fastify 请求提取受控操作。两端仅接受 [Decision](../../../iam/authorization/openapi.yaml) 的八个必填字段和空计划。Node 沿用工作区已有的小响应上限 65,536 字节，逐块计数。业务用例仍校验助手、模式、所有者和幂等键。

首次复现个人提问可用 selectedOnly 获得 202，限制允许字段、ask 与 auto 后返回 403。会话创建禁止附带启动标识。单独的合成演示仍使用原装配。额外字段和分块超限响应原本可通过服务校验。真实 SSO 下向网关收到的成功决策注入额外字段，原本返回 200。修正服务和网关的检查。为避免配置节和框架配置服务的构造参数匹配歧义，中止一次增量编译，改由站点传入配置键后重建。

在本工作树冻结安装 Node.js 24.19.0、pnpm 10.33.4 对应依赖，构建 AI API 和 File 访问包，AI API 类型检查和 `pnpm check:deps` 通过。独立复制同一基线的 sso、iam-admin、ai-assistant 和 ai-admin 构建产物，未更改前端。复验命令从仓库根目录执行。

```sh
(cd nodejs && pnpm install --frozen-lockfile && pnpm --filter @nexus/ai-api build && pnpm --filter @nexus/file-access build && pnpm --filter @nexus/ai-api typecheck && pnpm check:deps)
(cd nodejs && OTEL_TRACES_SAMPLER=always_off node --test --test-isolation=none services/ai-api/test/{iam,assistant,admin,branches,controls,knowledge-scope,skills}.test.mjs)
(cd aspnet-core && unset Audit__RetentionDays && DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 NEXUS_AI_BROWSER=1 NEXUS_NODE_FILE_ACCESS=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --filter 'FullyQualifiedName~AssistantSsoTests|FullyQualifiedName~AiAdminSsoTests|FullyQualifiedName~.Node_|FullyQualifiedName~IntegrationTests.Architecture')
```

- Node 定向回归 37 项通过，零跳过。验证会话、决策和拒绝响应超限时取消读取，额外字段导致 HTTP 503，未登记用途不写入 Run。合成演示的分支、资料、技能、重新分析和控制仍可使用。
- .NET 10 首轮恢复并构建，修复后用 `--no-restore` 增量构建，运行上述筛选范围 10 项通过，零跳过。真实登录的个人用户刷新后没有重复请求，同一登录下第二标签重试获得原 Run，异参返回 409。指定手册、编辑、重新生成、重新分析和技能经网关及服务直调均返回 403，快照只有原 Run。异常决策在网关返回 503，未到达服务。另一用户、撤权、版本变更、审计及管理站点目录拒绝验证通过。
- 五个新增异步测试补齐 Async 后缀。原有类名和 `.Node_` 过滤器保持有效，三项互操作与五项 IAM 架构检查均计入上述 10 项。真实 File 同一版本的三类身份联调仍为 **BLOCKED**，缺少逐版本授权和读取契约。本票未重复运行全栈回归。
- 核对 9 份 Markdown 的 242 条本地链接、文档目录、五个清单入口与 OpenAPI 方法和路径，检查 Git 空白。
