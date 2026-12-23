Status: ready-for-agent
Blocked by: None

# IAM 独立弹窗

在 IAM Admin 实现 [useModal 契约](../../../apps/docs/form-and-modal.md)，从独立模块直接导出。独立宿主测试直接导入该模块，无需 01 的表单或测试入口。暂不改公共测试入口或 `src/hooks/index.ts`，由 04 组合验证。

## 验收条件

- [x] 类型化配置、可选业务事件与默认插槽可独立使用。带参打开替换上下文，无参打开清空，关闭被拒时保留，实际关闭后清空。可临时更新标题等展示属性。
- [x] 通过公开交互验证无表单弹窗、初始化期间及失败时禁止确认、允许取消或重试、异步确认等待和防重、异常恢复与业务显式关闭。弹窗不操作子表单。
- [x] 独立测试多实例、同一数据连续打开、旧初始化与关闭事件、旧确认回调晚到。旧操作不能覆盖新上下文或释放新锁。
- [x] 在应用根目录独立执行自动化测试、类型检查和生产构建，记录命令与结果。

## Comments

### 2026-12-23 实施与验证

从集成分支 `e32fff4` 开始，在 [modal.ts](../../../apps/iam-admin/src/hooks/modal.ts) 导出 `useModal`、`ModalConfig`、`ModalEvents` 和 `ModalScope`。事件通过本次打开的 `scope` 读取数据、改标题或关闭，异步回填前可用 `scope.isCurrent()` 判断。初始化异常后可取消或再次调用 `open` 重试。保留 Vben 默认插槽，不依赖 Form。

[独立宿主](../../../apps/iam-admin/tests/modal.html)和[浏览器用例](../../../apps/iam-admin/tests/modal.test.mjs)从模块直接导入。逐项先复现问题再修改。例如连续打开时旧提交锁使第二次确认计数仍为 1，关闭许可返回与原生关闭之间切换记录会把新数据清成 `undefined`。按本次打开隔离提交状态，并在确认仍是当前操作时同步执行关闭。

在 `apps/iam-admin` 根目录执行，Node 24.19.0，pnpm 10.33.4。

- Static Analysis 通过 `corepack pnpm typecheck`。实现仅依赖本应用的 `@vben/common-ui`，未改 vendor 和公共导出。
- Build Verification 通过 `corepack pnpm build`，生产构建转换 7913 个模块。公共入口与业务页接入留给 04。
- Integration Test 通过 `node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/modal.test.mjs`，Chrome 下 6 项全部通过。覆盖上下文、异步关闭拦截与通知、同一记录多次初始化、失败恢复、重复确认、显式关闭和跨实例隔离。首次用相对路径启动时 Sass 无法解析入口，使用绝对路径后通过。验证临时使用 01 的 `tests/browser.mjs` 与 `playwright-core@1.56.1`，公共入口与开发依赖由 01 提交。

- 已解决。`aa64bda` 实现独立弹窗，`08b4e2d` 接入公共入口。集成至 `6464cac` 后，6 项独立弹窗测试全部通过，覆盖关闭拦截、失败恢复、重复确认和过期回调隔离。
