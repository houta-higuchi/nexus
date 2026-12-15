# Vue 测试执行参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- 三个应用当前只有 `typecheck` / `build` 等脚本，没有应用单测。
- 命令必须在应用根执行：`corepack pnpm typecheck`、`corepack pnpm build`。
- `vendor/vben/` 的测试源码不是应用测试基础设施；不得用来替代应用验证。

## 执行规则

- 绿测/最终验证仅通过 runner 执行已批准 profile（cwd 为应用根）；核对 runner/reducer 记录的工作目录、退出码、summary 与 result 摘要。
- `TC-SA-*`（typecheck）与 `TC-BV-*`（build）核对 `exit-code` 检查结果；不得用「构建通过」推断行为验收通过（行为须由 Unit/Integration 覆盖）。
- 无可用自动化断言/命令、缺必需 profile 或缺少工程时记 `BLOCKED`；不得记为 `UNVERIFIED` 或 PASS。
- 不修改文件、不更新快照、不安装依赖、不跑 vendor 测试。
- 指纹：有应用测试文件（Unit/Integration cases）由 runner 计算、reducer 核对；checks-only 记 `N/A`。

## TODO

- [ ] 引入应用测试框架后补充组件/页面/路由测试执行矩阵。
- [ ] 补充 Integration check 的 `preconditions` 与证据规则。
