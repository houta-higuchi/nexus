Status: ready-for-agent
Blocked by: None

# IAM 表单与浏览器测试入口

在 IAM Admin 复用本地适配层实现 [useForm 契约](../../../apps/docs/form-and-modal.md)，提供最小可重复的浏览器测试入口和独立宿主。负责公共测试配置及入口文件，避免与 02 的独立模块重叠。不改用户页。

## 验收条件

- [x] 配置与事件分离，返回组件和类型化 API。静态与响应式配置、字段联动、只读选项来源及双向绑定可用，变更字段保留无关输入。
- [x] 通过公开组件、事件和 API 独立验证未校验取值、局部回填、恢复初值、清除错误及多实例隔离。校验失败显示字段错误并返回 undefined，成功取得类型化数据，两者均不触发提交。
- [x] 查询提交、用户重置各只通知一次。程序重置无回调，默认无独立提交入口。测试无需弹窗或用户 API。
- [x] 在应用根目录运行自动化测试、类型检查与生产构建，记录命令与结果。

## Comments

### 2026-12-23 · 实施与验证

- 基线为 `vben-conventions-integration` 的 `e32fff4`。在 [独立表单宿主](../../../apps/iam-admin/tests/FormHost.vue) 使用本地适配器，公开导出位于 [hooks/form.ts](../../../apps/iam-admin/src/hooks/form.ts)，由 04 汇总入口。未改业务页面、vendor、其他应用和后端。
- 测试复用 Node 测试框架和本机 Chrome，新增开发依赖 `playwright-core@1.56.1`。[浏览器入口](../../../apps/iam-admin/tests/browser.mjs) 在回环地址临时端口启动 Vite，每个用例独立浏览器上下文。启动方法见 [IAM Admin 说明](../../../apps/iam-admin/README.MD)。
- 逐项观察失败后再实现。首次加载找不到表单模块，随后分别捕获缺少校验取值、程序重置、查询通知、响应式字段和局部配置更新的失败。[用例](../../../apps/iam-admin/tests/form.test.mjs) 只使用公开 API、组件交互及事件结果。校验失败时 Vben 会将字段错误写入控制台。

在 `apps/iam-admin` 执行，Node 24.19.0，pnpm 10.33.4。

- 安装时单独增加根包依赖未链接全部子包，导致 Vben stub 失败。改用 `pnpm install --offline --frozen-lockfile` 后 32 个工作区项目安装通过。Sass 在 Node 单进程测试模式下需要绝对路径，`pnpm test` 使用当前目录展开测试入口。
- Static Analysis 通过 `pnpm typecheck`。首次[类型用例](../../../apps/iam-admin/tests/form.types.ts)暴露 Vben 兜底分支放行了错误的组件名和属性类型。收紧到适配器组件、内置组件与 Vue 组件后，组件、属性、事件及回填类型检查均通过。
- Build Verification 通过 `pnpm build`，转换 7913 个模块，产物中没有测试宿主。此时尚未在业务页接线。
- Integration Test 在同步 `aa64bda` 后通过 `pnpm test`。Chrome 下 12 项通过，0 失败、0 跳过。表单 6 项覆盖输入框与开关双向绑定、局部回填、未校验取值、校验错误与取值、重置和多实例隔离、用户查询与回车、配置工厂、字段联动、ApiSelect 及局部标签更新。其余为工单 02 的 6 项独立弹窗回归。本轮未包含随后集成的 03 用户 API 用例。

- 已解决。`64b0330` 实现表单和浏览器测试入口，`6464cac` 修正异步校验及重置通知。IAM 的 8 项独立表单测试全部通过。类型检查和生产构建通过。
