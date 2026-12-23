Status: ready-for-agent
Blocked by: 04

# File Admin 独立接入表单和弹窗

以 IAM 验证后的公开契约为准，在 File Admin 复用本地适配器并补齐最小测试入口。保持应用独立，不复制 IAM 页面，不迁移 File 业务页。

## 验收条件

- [x] 两端配置、类型、事件、导出及默认交互一致。无跨应用内部引用，无 vendor 修改。
- [x] 用同组公开契约用例驱动本地最小宿主，覆盖独立表单、无表单弹窗与组合场景，验证绑定、动态字段、校验、重置、单一提交、上下文、关闭拦截、异步防重、失败恢复、显式关闭、实例与过期回调隔离。
- [x] 在 File Admin 根目录独立执行自动化测试、类型检查和生产构建，记录命令与结果。

## Comments

### 2026-12-23 实施与验证

- 基线为 `vben-conventions-integration` 的 `08b4e2d`。File 在 [hooks 入口](../../../apps/file-admin/src/hooks/index.ts) 导出本地表单和弹窗，沿用自身适配器与 Vben 副本。逐文件对比两端的三个 hooks 文件和表单、弹窗公开用例，内容一致。未改业务页面、IAM、vendor 或后端。
- [测试入口](../../../apps/file-admin/README.MD) 使用 Node 测试框架、开发依赖 `playwright-core@1.56.1` 和本机 Chrome。依次先运行宿主再接入本地模块。首次限时运行表单用例超时，Vite 解析和类型检查确认缺少 `#/hooks/form`。独立弹窗和组合宿主也分别复现了缺少弹窗模块及公共导出的失败。
- [组合用例](../../../apps/file-admin/tests/editor.test.mjs) 通过[文件名编辑宿主](../../../apps/file-admin/tests/EditorHost.vue) 验证弹窗挂载后回填，校验失败显示字段错误且不提交，修正后回车再双击确认只提交一次并显式关闭。宿主仅用于测试，无需网关和业务 API。

在 `apps/file-admin` 根目录执行，Node 24.19.0、pnpm 10.33.4，设置 `GOMAXPROCS=2 RAYON_NUM_THREADS=2`。

- `corepack pnpm install --offline --frozen-lockfile` 在 32 个工作区项目安装通过，已检查 Vite 配置 stub 产物。
- Static Analysis 通过 `corepack pnpm typecheck`，包含测试宿主和表单类型用例。已检查无跨应用导入，工单及应用说明的相对链接有效。
- Integration Test 通过 `corepack pnpm test`。首次全量运行时，组合用例未匹配到 Ant Design Vue 渲染的“保 存”按钮。调整测试以允许按钮文字间的空白后重新执行，表单 6 项、弹窗 6 项、组合 1 项共 13 项通过，0 失败、0 跳过。无效输入用例出现预期的 Vben 校验日志。
- Build Verification 通过 `corepack pnpm build`，转换 7895 个模块，生成 `dist/index.html`。测试宿主未进入生产构建。

- 已解决。`650928a` 接入 File 本地封装，`6464cac` 同步表单修正。与 IAM 的公开导出及表单、弹窗测试一致。File 的 8 项表单、6 项弹窗和 1 项插槽组合测试共 15/15 通过，类型检查与生产构建通过。
