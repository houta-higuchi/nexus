Status: ready-for-agent
Blocked by: None

# IAM 用户管理 Grid 试点与浏览器回归

按[规格](../spec.md)和[实施记录](../../../docs/agents/setup/changes/0007-vben-grid-implementation.md)迁移[用户管理页](../../../apps/iam-admin/src/views/users/index.vue)和[同级配置](../../../apps/iam-admin/src/views/users/config/)。先验证[本地适配器](../../../apps/iam-admin/src/adapter/vxe-table.ts)的实际行为，再补足页面处理。沿用[页面测试](../../../apps/iam-admin/tests/users.test.mjs)，操作真实路由、Grid、表单和弹窗，在 BFF 与 IAM HTTP 边界控制响应。按可见结果和实际请求验收，避免依赖组件私有状态或特定表格样式。

## 验收条件

- [ ] 用 useVbenVxeGrid、formOptions、proxyConfig 和 pagerConfig 接入 getUserList 与既有 items、total 映射。Grid 持有行、页码、总数和常规加载。移除原 Table 绑定、手动首屏读取与重复状态，不把整套逻辑挪入 hook。类型化查询和列配置独立，按用户 ID 标识行。用插槽展示状态、多个角色和目标操作，核对全部列、横向浏览、空值和本地时间。
- [ ] 单一查询入口。首屏、点击搜索、回车、翻页和重置每次只读一次，页码从 1 开始，每页固定 20 条。提交带空白的 alex 回首页，输入 brian 未提交时零读取，翻到第 2 页仍查 alex。重置清空草稿和已提交条件回首页。
- [ ] 可区分加载中、无匹配和读取失败。旧读取迟到成功或失败均不覆盖最新行、总数、页码和提示，提前结束也不解除当前加载。代理查询识别实际失败，失败不显示旧结果。首次失败可重试，新查询替代旧重试入口。
- [ ] 逐项断言写入目标、字段、次数及刷新请求。新增成功清空条件回首页。编辑、重置密码、分配角色、启停、解锁和强制下线成功刷新最新已提交条件和目标页，含在途页。保留操作确认，取消或校验失败零写入，连续确认至多写一次。
- [ ] 删除普通行保持当前目标。仅发起删除时已加载、只有一行且查询未变才直接回退一页，最低第 1 页，不额外读取空页。覆盖首页和末页唯一行、第 4 页删除期间切到第 2 页或改搜，写入后刷新最新目标，先前在途响应无法覆盖结果。
- [ ] 编辑被拒时保留输入且只提示一次。重试保存成功但刷新失败时关闭弹窗、提示写入已成功，重试只发一次原查询条件和页码的 GET。保留 useForm、useModal 实例划分、密码清理和重开隔离。
- [ ] 无 IAM.Users 时不展示页面且零查询。无 IAM.Roles 时可看角色但不可分配。角色读取失败禁止提交，重试可恢复。切换用户、重开弹窗与各行操作均核对目标 ID 与 DTO。
- [ ] 在 apps/iam-admin 根目录执行 Integration Test `corepack pnpm test`，保留用户 API、表单与弹窗回归。执行 Static Analysis `corepack pnpm typecheck`，核对职责简化、类型和模块边界。执行 Build Verification `corepack pnpm build` 并检查生产产物。记录命令、结果及实现差异，区分 HTTP 拦截测试和按需真实联调。

## Comments
