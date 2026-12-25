Status: ready-for-agent
Blocked by: None

# 01: Node.js 最小宿主

**What to build**

合成请求穿过契约和实现，非法依赖无法构建。

Phase 0 · 规格用户故事 79 · 验收 T01

**不涉及范围**　正式业务模块、真实模型和企业身份接入。

## 验收条件

- [x] Build Verification · 锁定 Node.js、pnpm、TypeScript、NestJS、Fastify 和 Pi 版本，按工作区说明从干净安装分别构建契约、实现和最小宿主。
- [x] Build Verification · 启动宿主，发起合成查询并得到契约声明的结果，替换装配实现后调用方无需修改。
- [x] Static Analysis · 用 dependency-cruiser 和清单检查验证合法依赖通过，跨包深层导入、反向依赖、循环及契约泄漏 Pi 类型的样本分别失败。

## 实施约束

实施前登记变更，遵守仓库的模块边界和验证规范。仅用隔离合成资料。记录环境版本、复现输入、实际观测、失败条件及推荐路径。原型结果不能替代生产验收。

## Comments

基线 `569b4f3`，见[实施记录](../../../docs/ai/assistant/changes/0005-01-host.md)。以下命令在 [nodejs/](../../../nodejs/README.md) 执行。

```sh
pnpm install --frozen-lockfile
pnpm --filter @nexus/probe-contracts build
pnpm --filter @nexus/probe-core build
pnpm --filter @nexus/ai-api build
pnpm build
pnpm typecheck
pnpm check:deps
pnpm test
pnpm start
```

三个包的构建、类型检查、合法依赖和 10 项测试通过。相同 HTTP 请求随装配返回 75 或 85，六类非法依赖样例均命中预期规则。Pi 仅验证入口加载，正式能力另行验证。
