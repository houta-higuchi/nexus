# Vue 测试设计参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- 应用：`apps/iam-admin`、`apps/file-admin`、`apps/sso`；两个 admin 基于 Vben Admin v5，各自私有 `vendor/vben/`，使用 Ant Design Vue。
- 各应用 `package.json` 现有脚本只有 `build`、`dev`、`postinstall`、`preview`、`typecheck`；没有 `test`/`lint`，没有应用单测框架。
- `typecheck` / `build` 必须在各应用根目录执行：`corepack pnpm typecheck`、`corepack pnpm build`。
- `vendor/vben/` 内的测试源码不属于应用测试基础设施，不得作为测试根或复用其测试配置。

## 设计规则

- 没有应用单测框架时，不虚构 `TC-U-*` / `TC-I-*`（cases）、`pnpm test`、Vitest/Jest 或组件测试。
- `corepack pnpm typecheck` 可映射 `TC-SA-*`（Static Analysis），`corepack pnpm build` 可映射 `TC-BV-*`（Build Verification）；不得用它们替代行为验收。
- 行为验收只有存在真实可执行且可判定结果的 Integration check（写明命令、`preconditions`、预期退出码）时才可覆盖；否则返回 `needs_input`，不得设计手工/浏览器用例或降级为 `UNVERIFIED`。
- 不修改 `vendor/`、不新增测试依赖/配置/脚本。

## TODO

- [ ] 补充组件/页面/路由/权限测试层级与四类命令矩阵。
- [ ] 引入应用测试框架后补齐 Vitest/Cypress/Playwright 约定。
