# 0007 IAM 用户管理 Vben Grid 试点实施

## 变更背景

用户管理页自行维护列表数据和分页，通用加载逻辑与写入后的业务判断混在一起。本次按[规格记录](0006-vben-grid-spec.md)推进前端模块设计变更，以本地 main 的 `34fb445` 为基线。

## 变更内容与范围

用户已批准[试点规格](../../../../.scratch/vben-grid/spec.md)，包括使用 Grid 的 formOptions 承载用户名查询，以及在真实浏览器页面拦截 BFF 与 IAM HTTP 请求的验收方案。

1. [工单 01](../../../../.scratch/vben-grid/issues/01-users.md)仅迁移 IAM Admin [用户管理](../../../../apps/iam-admin/src/views/users/)及同级配置，补齐[浏览器集成测试](../../../../apps/iam-admin/tests/users.test.mjs)。应用本地 Grid 负责查询表单、列表、分页与常规加载，页面保留权限、弹窗、写入、刷新和故障恢复。
2. 试点通过后按[工单 02](../../../../.scratch/vben-grid/issues/02-docs.md)同步 Vben 开发规则、指南和用户管理示例，明确验证过的适用条件。

## 不涉及范围

不迁移其他页面、File Admin 或 SSO。不修改 vendor、全局 Grid 默认值、表单与弹窗公共契约、IAM API、数据库、授权或密码策略。不增加第三方依赖、跨应用共享运行时、通用 CRUD 引擎、useTable、导出、批量操作、列个性化或排序。

## 影响分析

复用本地适配器和具名用户 API，无新增模块依赖。查询草稿、请求乱序、删除末行与写入期间切换页面可能导致显示错误目标，刷新失败也可能诱发重复写入。通过 HTTP 请求参数、次数、响应顺序和页面结果验证这些边界。若关键行为无法满足，保留验收条件，记录具体用例并重新评审方案。

## 最终实施结果

IAM 用户管理使用本地 `useVbenVxeGrid<User>`，由 Grid 管理查询输入和提交值、行、页码、总数及加载状态。移除了独立查询表单、手动首屏请求、Table 分页绑定和页面中的重复状态。查询和列配置位于同级 `config/`，权限、操作确认、三组表单和弹窗、写入与重试仍由页面处理。[页面约定](../../../../apps/docs/coding-conventions.md)和[用户管理示例](../../../../apps/docs/examples/user-management.md)已同步，缺少总数的接口需另行评估。

新增成功清空筛选并回首页。其他写入刷新最新已提交条件和目标页，包括正在加载的页。只有发起删除时已加载、该页仅一行、页码大于 1 且查询未变，才直接回退一页。写入成功后刷新失败，只重试读取。

### 实施差异及原因

试点复现了在 `ajax.query` 等待网络时后续查询被忽略、读取失败后仍显示旧行的问题。页面改在 `ajax.beforeQuery` 等待请求，以请求序号拦截过期响应，只有最新请求能结束加载。成功时 `ajax.query` 复用同一次读取，沿用适配器的 `items` 和 `total` 映射。失败时清空旧行、隐藏总数并保留重试目标。未改动全局行为，验收范围不变。

### 验证结果

[工单 01](../../../../.scratch/vben-grid/issues/01-users.md)记录了 `cce3006` 的验证环境和命令，在 `apps/iam-admin` 根目录执行。

| 类别 | 结果 |
| --- | --- |
| Integration Test | `corepack pnpm test` 通过 33 项，0 失败，0 跳过。Chrome 操作真实页面，在 BFF 和 IAM HTTP 边界控制响应，覆盖并发、权限、写入刷新、失败重试及用户 API、表单和弹窗回归。未涉及真实登录或密码恢复流程，未运行真实网关与后端联调。 |
| Static Analysis | `corepack pnpm typecheck` 通过。核对配置类型、单一查询入口和模块边界，未引入跨应用依赖。 |
| Build Verification | `corepack pnpm build` 通过，转换 8326 个模块，确认生成非空的 `dist/index.html` 和用户页脚本。 |
| Static Analysis（文档） | [工单 02](../../../../.scratch/vben-grid/issues/02-docs.md)核对目录、相对链接、6 段页面示例、两端的公开导出、适配器映射及验证命令。仅改文档，沿用工单 01 的产品验证结果。 |

### 评审修正范围

在本次试点范围内修正空白错误消息导致的误报、筛选结果减少后目标页越界和旧刷新阻塞新操作的问题。用户列的字段名按用户属性检查，删除并发用例集中声明场景数据。沿用真实页面与 HTTP 边界验证，检查越界后读取次数、重试与乱序行为，同步页面约定与示例。既有不涉及范围保持不变。

### 评审修正与验证

在 Chrome 复现了普通读取失败却提示没有匹配用户、筛选后页码越界却未补读、旧刷新悬挂导致新结果无法编辑的问题。普通读取失败时空白消息使用兜底提示。VXE 只会钳制页码，页面改为在代理交付结果前用 `setCurrentPage` 切到最后有效页并补读。只有总数大于零且目标页严格减小时才补读，沿用原查询条件、请求序号和刷新语义。行写入结束即释放写锁，读取期间由 Grid 控制行操作。两种删除并发用例集中声明场景数据。

用户列将可选 `field` 限定为 `keyof User`。使用临时列配置将 `userName` 改成 `userNmae`，修正前类型检查通过，修正后得到 TS2820，提示正确字段名。临时文件已移除。

在 `apps/iam-admin` 根目录使用 Node 24.19.0、pnpm 10.33.4 和 `GOMAXPROCS=2 RAYON_NUM_THREADS=2` 验证。`corepack pnpm install --offline --frozen-lockfile` 成功，已核对 Vite 配置 stub。

- Integration Test 初次全量测试中，编辑弹窗尚未回填便读取了用户名。改为等待输入框可见后再断言，重跑 `corepack pnpm test` 通过 37 项，0 失败，0 跳过。沿用 Chrome 真实页面和 HTTP 拦截，未联调真实网关及后端。
- Static Analysis 恢复正式配置后 `corepack pnpm typecheck` 通过。核对 3 份文档的 40 个相对链接及 6 段页面示例，均与当前目录和源码一致。
- Build Verification 通过 `corepack pnpm build`，转换 8326 个模块，核对非空的 `dist/index.html` 和包含兜底消息的 `dist/js/users-DLBHQrZ7.js`。

全量重跑时 Vite 记录了一次 `ResizeObserver loop completed with undelivered notifications`。使用临时 `window.error` 监听器单独复跑该场景 3 次，全部通过，其中 1 次出现相同通知。当时已确认解锁，加载反馈与确认框同时可见。事件来源为用户页第 0 行，无 JavaScript 调用栈，`@vite/client:370` 为错误转发位置，无法定位具体组件。未观察到该通知影响后续搜索、编辑和新增按钮状态、编辑目标、请求次数或迟到响应隔离。未屏蔽通知或改动全局行为。
