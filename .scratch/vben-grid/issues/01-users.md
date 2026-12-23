Status: ready-for-agent
Blocked by: None

# IAM 用户管理 Grid 试点与浏览器回归

按[规格](../spec.md)和[实施记录](../../../docs/agents/setup/changes/0007-vben-grid-implementation.md)迁移[用户管理页](../../../apps/iam-admin/src/views/users/index.vue)和[同级配置](../../../apps/iam-admin/src/views/users/config/)。先验证[本地适配器](../../../apps/iam-admin/src/adapter/vxe-table.ts)的实际行为，再补足页面处理。沿用[页面测试](../../../apps/iam-admin/tests/users.test.mjs)，操作真实路由、Grid、表单和弹窗，在 BFF 与 IAM HTTP 边界控制响应。按可见结果和实际请求验收，避免依赖组件私有状态或特定表格样式。

## 验收条件

- [x] 用 useVbenVxeGrid、formOptions、proxyConfig 和 pagerConfig 接入 getUserList 与既有 items、total 映射。Grid 持有行、页码、总数和常规加载。移除原 Table 绑定、手动首屏读取与重复状态，不把整套逻辑挪入 hook。类型化查询和列配置独立，按用户 ID 标识行。用插槽展示状态、多个角色和目标操作，核对全部列、横向浏览、空值和本地时间。
- [x] 单一查询入口。首屏、点击搜索、回车、翻页和重置每次只读一次，页码从 1 开始，每页固定 20 条。提交带空白的 alex 回首页，输入 brian 未提交时零读取，翻到第 2 页仍查 alex。重置清空草稿和已提交条件回首页。
- [x] 可区分加载中、无匹配和读取失败。旧读取迟到成功或失败均不覆盖最新行、总数、页码和提示，提前结束也不解除当前加载。代理查询识别实际失败，失败不显示旧结果。首次失败可重试，新查询替代旧重试入口。
- [x] 逐项断言写入目标、字段、次数及刷新请求。新增成功清空条件回首页。编辑、重置密码、分配角色、启停、解锁和强制下线成功刷新最新已提交条件和目标页，含在途页。保留操作确认，取消或校验失败零写入，连续确认至多写一次。
- [x] 删除普通行保持当前目标。仅发起删除时已加载、只有一行且查询未变才直接回退一页，最低第 1 页，不额外读取空页。覆盖首页和末页唯一行、第 4 页删除期间切到第 2 页或改搜，写入后刷新最新目标，先前在途响应无法覆盖结果。
- [x] 编辑被拒时保留输入且只提示一次。重试保存成功但刷新失败时关闭弹窗、提示写入已成功，重试只发一次原查询条件和页码的 GET。保留 useForm、useModal 实例划分、密码清理和重开隔离。
- [x] 无 IAM.Users 时不展示页面且零查询。无 IAM.Roles 时可看角色但不可分配。角色读取失败禁止提交，重试可恢复。切换用户、重开弹窗与各行操作均核对目标 ID 与 DTO。
- [x] 在 apps/iam-admin 根目录执行 Integration Test `corepack pnpm test`，保留用户 API、表单与弹窗回归。执行 Static Analysis `corepack pnpm typecheck`，核对职责简化、类型和模块边界。执行 Build Verification `corepack pnpm build` 并检查生产产物。记录命令、结果及实现差异，区分 HTTP 拦截测试和按需真实联调。

## Comments

### 2026-12-23 实施与验证

基于 `vben-grid-integration` 的 `ef55cb9`。用户页使用本应用的 Grid 和具名用户 API，保留新增与编辑、重置密码、分配角色三组表单与弹窗。未改动 vendor、全局配置、依赖、权限、接口或其他页面。

- Grid 自动加载，使用 `formOptions` 保留草稿与已提交条件。移除独立查询表单、挂载读取、手工分页绑定及页面的行、页码、目标页、总数和加载状态副本。按用户 ID 标识行，使用原有 `items` 和 `total` 映射及固定 20 条的内置分页器。
- 在 Chrome 复现了两个默认行为。网络读取放在 `ajax.query` 时，旧请求未结束会丢弃新查询。读取被拒时，旧行仍会显示。页面改在 `ajax.beforeQuery` 等待请求，过期响应返回 `false`，仅将最新成功请求交给 `ajax.query` 映射。通过 Grid 的加载状态禁用行操作，仍允许搜索和翻页。最新请求失败时清空行并隐藏总数，保留目标页供重试。
- 写入后用 `query` 刷新当前目标。新增清空输入和提交值后用 `reload` 回首页。仅当发起删除时页面已加载且只有一行、页码大于 1、期间未切换查询时，先设置上一页再读一次。浏览器测试记录包括拒绝响应和延迟响应在内的所有用户请求，核对参数、目标、请求体和次数。

在 `apps/iam-admin` 根目录执行，使用 Node 24.19.0、pnpm 10.33.4，测试、类型检查和构建设置 `GOMAXPROCS=2 RAYON_NUM_THREADS=2`。

- `corepack pnpm install --offline --frozen-lockfile` 安装通过，确认生成 `vendor/vben/internal/vite-config/dist/index.mjs`。
- Integration Test 通过 `corepack pnpm test`，33 项通过，0 失败，0 跳过。Chrome 操作真实用户页，在 BFF 与 IAM HTTP 边界控制响应，保留表单、弹窗与用户 API 回归。无效输入用例出现预期校验日志。本工单未改动真实登录或密码恢复流程，以上结果不包含真实网关和后端联调。
- Static Analysis 通过 `corepack pnpm typecheck`。核对本地适配器、用户类型、查询配置与列配置的引用，未增加跨模块依赖。工单 6 个相对链接有效。
- Build Verification 通过 `corepack pnpm build`，转换 8326 个模块。确认生成非空的 `dist/index.html`，并在 `dist/js/users-BB70IG29.js` 中核对用户页的加载与空结果文案。

- 已解决。`cce3006` 完成用户管理迁移，`60e655e` 补齐页码越界、空白错误消息和旧刷新阻塞新操作的回归，收紧列字段类型。[最终复验](../../../docs/agents/setup/changes/0007-vben-grid-implementation.md#评审修正与验证)通过 37 项，0 失败、0 跳过，类型检查与生产构建通过。记录了偶发的 ResizeObserver 通知，未观察到对操作结果的影响。
