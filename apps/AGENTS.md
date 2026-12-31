# Vben 业务页面开发规范

所有应用新增或修改受控页面、按钮或请求时，按[统一授权接入指南](../docs/iam/authorization/integration.md#新增或修改功能的接入示例)核对操作和字段。菜单、路由、行操作与表单使用服务端提供的许可，禁止用角色名推断权限。按可写范围提交，服务端拒绝时停止操作。Vben 示例见[权限展示与提交](docs/coding-conventions.md#权限展示与提交)。

**先逐个确认目标应用是否使用 Vben。** 以下规则只适用于使用 Vben 的应用，当前为 [IAM Admin](iam-admin/README.MD)、[File Admin](file-admin/README.MD) 和 [AI Admin](ai-admin/README.md)。SSO 及其他非 Vben 应用沿用各自做法，跳过本文件其余规则。

遵循[仓库规范](../AGENTS.md)。先读[运行说明](README.md)、应用 README 和[页面约定](docs/coding-conventions.md)。涉及列表、表单或弹窗时核对[公开契约](docs/form-and-modal.md)、本应用实际导出和[用户管理示例](docs/examples/user-management.md)。

- 新业务页在 `src/views/<业务>/index.vue` 按操作组织状态、组件和事件，生命周期放在末尾。存量页按功能迁移。允许同页多个实例，新增和编辑默认共用一组，其他操作独立。只为独立复杂流程或实际复用提取组件或 hook，不按行数或弹窗数量拆分。
- 同级 `config/` 放类型化字段、校验、联动、列和展示配置。可声明只读选项来源，禁止在配置中写数据、导航、刷新或控制弹窗。行操作用插槽。
- 返回 `items` 和 `total` 的标准服务端分页列表优先使用本应用 `#/adapter/vxe-table` 的 `useVbenVxeGrid`。查询用 `formOptions`，请求和分页用 `proxyConfig`、`pagerConfig`。避免重复维护列表状态或手动首屏读取。页面处理请求乱序、写入后刷新与重试。缺少总数时单独评估，禁止模拟总数。
- 独立表单、弹窗表单和弹窗从本应用 `#/hooks` 使用 `useForm(config, events?)` 和 `useModal(config, events?)`。简单确认框和展示组件可直接使用。特殊交互需说明封装的局限，将底层实现隔离到独立组件。禁止跨应用导入内部实现或修改 vendor 实现本规范。
- Form 持有输入，Modal 通过默认插槽组合内容。挂载后重置再回填，异步返回先检查 `scope.isCurrent()`。初始化失败保持禁止确认，允许取消或重试。允许关闭后在卸载前清理敏感值。
- 弹窗只从 `onConfirm` 校验并提交。调用具名业务 API，按操作选取 DTO 字段，保留既有权限和业务语义。失败保留输入，同一错误只提示一次。成功显式关闭，刷新失败只重试读取。
- 在每个受影响应用根目录分别执行[测试、类型检查和构建](docs/README.md)。
