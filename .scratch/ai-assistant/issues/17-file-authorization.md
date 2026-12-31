Status: ready-for-agent
Blocked by: 01

# 17: 文件授权联调

**What to build**

区分用户委派、索引机器和任务身份，故障时拒绝读取。

Phase 2 · 规格用户故事 38、39、40 · 验收 T10

**外部前置条件**　IAM P7 的机器身份、代表用户调用和后台任务身份，以及 P9 的 File 逐资源授权。与 IAM 授权工单 31、33、34、42、43 协调，合成权限契约测试不能代替真实服务联调。 缺失时将相应联调记为 BLOCKED。

**不涉及范围**　修改 IAM 决策规则、代建 File 资源权限或以索引账号替代用户。

## 验收条件

- [ ] Integration Test · 在隔离数据上经真实 IAM 和 File 以用户委派、机器索引、代表用户的任务身份调用相同版本，核对服务与用户授权交集。
- [ ] Integration Test · 同一操作绑定通过时的授权快照，撤权后的独立调用、恢复和重试均拒绝，客户端伪造主体或任务标识不能扩大权限。
- [ ] Integration Test · 高权限请求预热后换窄权限用户，授权服务不可用时也不得获取受限名称、内容或下载地址。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `ba2d35c`。见[实施记录](../../../docs/ai/assistant/changes/0021-17-file-authorization.md)和[装配约束](../../../docs/ai/knowledge/design.md)。在 [nodejs/](../../../nodejs/README.md) 执行。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/file-access build
pnpm build
pnpm typecheck
pnpm check:deps
pnpm test
pnpm --filter @nexus/file-access test
```

AI 侧 9 项隔离测试通过。验证三种入口、许可交集、快照固定、撤权和故障下不交付，以及 IAM 机器令牌与任务身份的请求和响应约束。T10 真实联调 BLOCKED。IAM 授权分支 3bedbc6 已有 31、34，尚缺 33 的实际委派和 43 的 File 资源范围接入，42 的检索契约验证也未完成。测试使用受控响应，三项真实验收均保留未勾选。

2026-12-26 · 主线并入后从 `aa62be91` 复验。见[主线联调记录和命令](../../../docs/ai/assistant/changes/0056-17-iam.md)、[集成测试入口](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。Node 24 与 AuthServer、IAM 隔离宿主通过管道交换真实 HTTP 请求和响应。验证受众、单条报告委派与目标复核、受保护任务发起关系和撤权后重试。File 指定版本在切换前通过站点读取，切换后机器直调 401，缺少资源许可时站点网关和直调均 403，执行器登记失效时均 503。未安装资源授权替身。

T10 仍为 **BLOCKED**。主线 42 的合成索引、43 的站点文件 ID 范围与 33 的报告附件均未提供 AI 三种调用身份的 File 版本授权和读取。尚不能以同版三种身份复验操作快照、撤权后的全部独立操作和用户切换后的缓存隔离。保留三项未勾选。

任务审计专项在主线复现拒绝事件错误显示为成功。使用工单 10 修正后的 UserTaskPolicy 复验，撤权前后各 3 条审计与实际准入一致。仅验证新事件，未修改历史审计。

2026-12-26 · 基线 `79c6b770` 的[复审](../../../docs/ai/assistant/changes/0059-review.md)仅为本票三项异步测试补齐 Async 后缀。原 `FullyQualifiedName~.Node_` 过滤器仍匹配全部三项，委派、任务身份与文件版本拒绝复验通过。真实 File 逐版本授权仍为 **BLOCKED**。

2026-12-27 · [同版联调](../../../docs/ai/assistant/changes/0079-same-version-access.md)在真实 IAM 和 File 上核对在线委派、索引机器及代用户任务读取同一 V3 的许可与审计。索引决策通过后收窄权限，本次读取成功，下一次网关与直调均拒绝。另验 Worker 重启后恢复与重试、伪造任务号、换人和授权中断。补充见[在线委派](../../../docs/ai/assistant/changes/0074-online-delegation.md)、[原件下载](../../../docs/ai/assistant/changes/0089-original-download.md)和[跨账号撤权](../../../docs/ai/assistant/changes/0111-31-warm-revocation.md)。仅限隔离样本，保留原勾选。
