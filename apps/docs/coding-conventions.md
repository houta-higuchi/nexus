# Vben 业务页面编码约定

适用范围见[开发指南](README.md)。以 [IAM 用户管理](../iam-admin/src/views/users/) 为例，页面负责操作顺序，配置描述界面，API 层负责请求。

## 从改动定位文件

| 改动 | 位置 | 约定 |
| --- | --- | --- |
| 调整查询条件或表格列 | [search.ts](../iam-admin/src/views/users/config/search.ts)、[columns.ts](../iam-admin/src/views/users/config/columns.ts) | 查询配置用 `FormConfig`，列从 `VxeTableGridColumns<User>` 取单列类型并将 `field` 限为 `keyof User`，按钮和复杂单元格用 Vue 插槽 |
| 调整布局、默认值、校验、显隐、国际化 | [user-form.ts](../iam-admin/src/views/users/config/user-form.ts)、[password-form.ts](../iam-admin/src/views/users/config/password-form.ts) | 用 TypeScript 对象和 `schema` 数组，以 `satisfies FormConfig` 或工厂返回类型约束字段 |
| 改标题和按钮文字 | [modals.ts](../iam-admin/src/views/users/config/modals.ts) | 简短配置可放在一起，临时标题用 `setState` |
| 改权限展示、初始化、保存顺序或刷新策略 | [index.vue](../iam-admin/src/views/users/index.vue) | 页面引入同级 `config/`，业务事件独立传入，禁止在配置中写数据、导航、刷新或控制弹窗 |
| 改路径、HTTP 方法、请求字段或响应处理 | [用户 API](../iam-admin/src/api/user/index.ts)、[请求层](../iam-admin/src/api/admin.ts) | 页面调用具名方法，API 层定义 DTO，通用协议、认证和错误处理留在请求层 |

表单值与 DTO 一致时可直接传递。有差异时按操作显式选取或转换字段。隐藏、禁用和类型断言都不能过滤运行时属性。业务 API 不操纵页面，普通增删改查无需另加 Service 或 Mapper。

## 权限展示与提交

按[统一授权接入指南](../../docs/iam/authorization/integration.md#新增或修改功能的接入示例)核对操作编码和 DTO。预览只用于展示，提交前以最新详情为准。缺少必要许可时禁用入口，隐藏字段不补默认值，脱敏占位值不得回写。测试无权、只读、部分可写和保存时撤权。

## 接入服务端分页列表

接口按页返回 `items` 和真实 `total` 时，优先从本应用 `#/adapter/vxe-table` 引入 `useVbenVxeGrid`。先核对本地映射和自动加载设置，参见 [IAM 适配器](../iam-admin/src/adapter/vxe-table.ts)。安全审计等接口缺少总数时，单独评估导航方式，不能用当前页行数推算总数。

- 将同级查询配置传给 `formOptions`，由 Grid 管理输入和已提交值。翻页只用已提交条件。同一查询不再挂载独立表单。
- 在 `gridOptions` 中配置列、稳定行键和 `pagerConfig`，通过 `proxyConfig.ajax` 调用具名 API。Grid 自动加载首屏，持有行、页码、总数和加载状态。页面无需另存副本或在挂载时再读一次。
- 页面判断哪个响应仍有效、写入后刷新哪一页，以及读取失败如何重试。参见[用户管理示例](examples/user-management.md)中的并发查询、删除回退与越界补读。

## 组织页面

导入与共享状态放在开头，按查询、列表、用户维护、重置密码、分配角色分区。每区就近放状态、组件和事件，页面生命周期集中在末尾。

- 表单和弹窗组件用业务名加 `Form` 或 `Modal`，实例用相应小驼峰名加 `Api`，例如 `UserForm`、`userFormApi`、`UserModal`、`userModalApi`。交互用 `handleEditUser`，请求用 `getUserList` 等具名方法。
- 同页可直接组合多个实例。新增和编辑默认共用一组。重置密码和分配角色各自管理输入、就绪状态、提交与错误。
- 页面私有类型、`components/`、`hooks/` 按需建立。具有独立复杂流程的表单或弹窗可提取到私有组件，内部继续使用[相同封装](form-and-modal.md)，页面传入上下文并响应结果。真实复用或需要独立维护复杂状态、订阅等生命周期时，若输入输出清晰且能降低理解成本，再提取 hook。跨页复用后再考虑提升到应用级目录。
- 不按文件行数或弹窗数量拆分。评审时检查能否在一个分区读懂打开、校验、写入、关闭和刷新，以及一个操作失败会不会改变另一个操作的输入或提交状态。

## 选择选项来源

静态选项直接配置。普通远程选项优先在 `ApiSelect` 声明只读查询和映射，参见[独立表单示例](../iam-admin/tests/FormHost.vue)。复用频繁或交互复杂时考虑业务选择器。页面已有数据或数据参与业务判断时，把结果传给配置工厂，例如[角色多选](../iam-admin/src/views/users/config/role-form.ts)。若空结果会影响授权，页面必须区分[加载失败与合法空结果](examples/user-management.md)，提供重试并控制提交。
