# useForm 与 useModal

[IAM](../iam-admin/src/hooks/index.ts) 和 [File](../file-admin/src/hooks/index.ts) 分别从本应用 `#/hooks` 导出相同契约。首参传完整配置，第二个可选参数传业务事件。每次调用返回组件和独立 API。表单可独立查询，弹窗可独立展示详情，也可通过默认插槽放入多个组件。弹窗不查找或重置子表单。

[用户管理列表](examples/user-management.md)的查询配置通过 Grid 的 `formOptions` 传入。Grid 负责提交和重置，`gridApi.formApi` 仅用于该查询。独立表单和弹窗内的表单继续使用下述 `useForm` 契约。

## useForm

[表单实现](../iam-admin/src/hooks/form.ts)导出 `FormConfig`、`FormSchema`、`FormEvents<T>` 和 `FormApi<T>`。用 `useForm<T>(config, events?)` 声明字段对象类型。Form 通过本应用[适配器](../iam-admin/src/adapter/form.ts)管理输入和双向绑定。页面通过 API 读写，避免维护另一份草稿。

| 调用 | 结果 |
| --- | --- |
| `await api.getValues()` | 读取未校验值，按 `Partial<T>` 处理 |
| `await api.validateAndGetValues()` | 成功返回 `T`，字段错误时显示提示并返回 `undefined`。若异步校验前后的值不同，同样返回 `undefined`，保留新输入供下次确认。均不触发提交回调 |
| `await api.setValues(partial)` | 局部回填，未提供的字段保留 |
| `await api.resetForm()` | 恢复初值并清理错误，不触发 `onReset` |
| `api.updateSchema(patch)` | 传入包含 `fieldName` 的补丁数组，用于少量临时调整 |

配置接受 `MaybeRef<FormConfig>`。字段之间用 `dependencies` 联动。字段和联动的 `rules` 支持适配器注册的 `required`、`selectRequired`、Zod 规则与 `null`。外部状态影响多个字段时用 `computed` 返回新配置，保留不受影响的输入。见[联动和远程选项示例](../iam-admin/tests/FormHost.vue)。

默认 `showDefaultActions` 和 `submitOnEnter` 均为 `false`。[独立查询示例](../iam-admin/tests/FormHost.vue)显式开启这两项，提交校验通过后调用 `onSubmit(values)`，点击重置时先重置再调用 `onReset()`。若启用 `submitOnChange`，程序重置和点击重置都不会额外触发 `onSubmit`，再次修改输入后恢复自动查询。弹窗表单只从 `onConfirm` 校验取值。若支持回车确认，也要经过同一个防重入口。

## useModal

[弹窗实现](../iam-admin/src/hooks/modal.ts)导出 `ModalConfig`、`ModalEvents<T>` 和 `ModalScope<T>`。用 `useModal<T>(config, events?)` 声明本次打开的上下文类型。

1. **打开。** `api.open(data)` 替换上下文，`api.open()` 清空旧数据。`api.getData()` 返回当前数据或 `undefined`，`api.setState(patch)` 可修改标题等展示属性。
2. **初始化。** 插槽挂载后在 `onOpened(scope)` 重置再回填。已打开时再次调用 `open` 会重新初始化。等待期间禁止确认，失败时抛出异常以保持禁用，允许取消或再次打开重试。
3. **确认。** `onConfirm(scope)` 执行期间，本实例等待并阻止重复提交。校验失败直接返回，写入失败保留输入，业务或请求层负责提示一次。回调结束后当前实例解锁。成功时业务代码显式调用 `await scope.close()`，再单独处理列表刷新。
4. **关闭。** `api.close()` 与 `scope.close()` 均遵守 `onBeforeClose(scope)`。返回 `false` 或抛错会拦截关闭并保留上下文。允许关闭时，在表单仍挂载的这个阶段清理敏感值。实际关闭后清空当前上下文，动画结束后通知 `onClosed()`。

每次打开都有独立的 `scope`，即使连续打开同一个用户也不同。异步回调使用 `scope.getData()` 获取本次数据，等待后先检查 `scope.isCurrent()` 再更新页面状态或回填。旧操作的 `scope.close()` 和 `scope.setState(patch)` 不影响新弹窗。参见[用户管理示例](examples/user-management.md)、[无表单弹窗](../iam-admin/tests/modal.html)和[插槽组合](../file-admin/tests/EditorHost.vue)。
