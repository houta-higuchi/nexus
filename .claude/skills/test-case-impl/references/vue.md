# Vue 测试实现参考（简版，待完善）

## 当前事实（2026-12-13 核对）

- `apps/iam-admin`、`apps/file-admin`、`apps/sso` 只有 `typecheck` / `build` 等脚本，没有应用单测框架或测试脚本。
- `vendor/vben/` 是各应用私有 vendor，其测试源码不是应用测试基础设施，不得作为测试根。
- 前端命令必须在应用根目录执行；不要从仓库根运行。

## 实现规则

- 当前 Vue 步骤只有 checks（Static Analysis / Build Verification / 真实可运行的 Integration check），不写测试文件或夹具；只通过 runner 执行已批准 `red` profile（`corepack pnpm typecheck` / `corepack pnpm build` 等），失败分类区分类型/构建基线与产品缺失。
- 若已批准映射要求 Vue 行为验收 `TC-U-*` / `TC-I-*` cases 但无应用测试框架，返回 `blocked`，由 Skill 回退测试设计/Plan；不得新增 Vitest/Jest/Cypress/Playwright、修改 `package.json`、锁文件或 `vendor/`。
- 无测试文件时测试指纹记 `N/A`；不得用 vendor 测试冒充应用测试；检查型 red 基线不得称为 TDD 红测。

## TODO

- [ ] 应用测试框架引入后补充测试根、组件/页面测试与命令。
- [ ] 补充可执行 Integration check 的夹具与证据规则。
