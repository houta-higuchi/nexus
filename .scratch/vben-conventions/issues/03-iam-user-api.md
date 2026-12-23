Status: ready-for-agent
Blocked by: None

# IAM 具名用户 API

将[用户管理页](../../../apps/iam-admin/src/views/users/index.vue)的用户请求收敛为具名方法和类型化 DTO，沿用请求层处理认证、协议及通用错误。仅接线现有操作，不重排页面，不依赖 01、02。

## 验收条件

- [x] 查询、用户资料维护、重置密码、角色读取与分配、启停、解锁、强制下线、软删除沿用现有接口与权限。页面无需拼接地址或处理响应包装，API 不控制 UI。
- [x] 通过现有用户页操作独立执行请求边界测试，核对请求目标、方法、分页参数和字段。新增含初始密码，编辑仅资料，重置仅目标用户的临时密码。显式投影不同 DTO，验证多余字段不会发出。
- [x] 验证请求失败可由调用方识别，角色加载失败与空列表有别。保留后端拒绝行为。
- [x] 在 IAM Admin 根目录执行类型检查和生产构建，记录测试与构建命令及结果。

## Comments

### 2026-12-23 实施与验证

- 基线 `vben-conventions-integration` 的 `e32fff4`。在 [用户 API](../../../apps/iam-admin/src/api/user/index.ts) 复用 `adminApi` 和 `listAll`，显式选取查询和写入字段。原用户页仅替换请求接线，保留权限判断、确认框和刷新规则。未改后端、vendor、其他应用或依赖。
- [API 测试](../../../apps/iam-admin/tests/users-api.test.mjs) 先因缺少用户 API 模块失败。补齐具名方法后，同一份带额外字段的输入分别新增、编辑和重置，只发送各自允许的字段。角色查询合法空列表返回空数组，第二页返回 403 时整次读取失败。
- [页面测试](../../../apps/iam-admin/tests/users.test.mjs) 在 Chrome 操作真实 `/#/users` 页面，拦截 BFF 和 IAM HTTP 请求，核对查询、维护、重置密码、分配角色和行操作的请求及错误提示。此处验证前端对拒绝响应的处理，未执行真实网关和后端测试。
- 在 `apps/iam-admin` 内执行。系统默认 Node 20 安装时 Vben stub 构建失败，切换 Node 24.19.0 后 `corepack pnpm install --offline --frozen-lockfile`、`corepack pnpm typecheck`、`corepack pnpm build` 通过。生产构建输出 `dist/index.html`。
- 独立工作树临时使用工单 01 的浏览器入口和 `playwright-core@1.56.1`，不重复提交测试基础设施。Sass 需要绝对脚本路径。浏览器回归中按标题定位可见角色选项，点弹窗标题收起下拉框，避免 Escape 关闭整个弹窗。行操作等上一条确认按钮消失再继续，避免状态刷新和弹出层关闭动画重叠。
- 在 IAM Admin 根目录执行 `node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/users*.test.mjs`，5 项全部通过，0 跳过。工单相对链接、请求层与应用依赖边界、`git diff --cached --check` 检查通过。

- 已解决。`799dbdc` 实现具名请求和 DTO 字段过滤。集成至 `6464cac` 后，2 项 API 测试和 12 项用户页面测试全部通过，覆盖请求目标、字段、权限拒绝及角色加载失败。
