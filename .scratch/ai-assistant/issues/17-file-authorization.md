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
