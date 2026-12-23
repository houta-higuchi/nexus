# useForm 与 useModal 的目标契约

仅适用于 Vben 项目。以下是拟由各应用 `#/hooks` 导出的能力，尚未实现。非 Vben 项目（含 SSO）不适用。设计背景见[方案](README.md)。

## 复用边界

| 现有实现（以 IAM 为例） | 已提供 | 项目封装补充 |
| --- | --- | --- |
| [表单适配器](../iam-admin/src/adapter/form.ts)与[组件注册](../iam-admin/src/adapter/component/index.ts) | 组件类型、规则、value / checked / fileList 双向绑定 | 统一默认值、类型导出和业务事件参数 |
| [Form API](../iam-admin/vendor/vben/packages/@core/ui-kit/form-ui/src/form-api.ts) | validate、getValues、setValues、resetForm、updateSchema | 校验取值、单一提交入口 |
| [Modal API](../iam-admin/vendor/vben/packages/@core/ui-kit/popup-ui/src/modal/modal-api.ts) | setData、getData、open、close、lock、unlock | 每次打开替换上下文，隔离异步确认，处理失败与解锁 |

File 使用[本应用适配器](../file-admin/src/adapter/form.ts)和自己的 Vben 副本。两个封装互不导入，模板通过默认插槽把 Form、详情或多个组件放入 Modal。无需自动查找或注册子表单。

## 业务侧调用

```ts
const [UserForm, userFormApi] = useForm<UserFormValues>(userFormConfig);

const [UserModal, userModalApi] = useModal<User>(userModalConfig, {
  onOpened: handleUserOpened,
  onConfirm: handleUserSave,
});
```

首参是完整的类型化配置对象，第二个可选参数是业务事件。项目类型复用本应用 Vben 类型并排除已由第二个参数接管的生命周期和提交回调。字段校验、联动和只读选项来源仍可写在配置中。保留原生能力，签名冲突时适配成下列业务契约，不直接给已有方法套类型断言。

### Form

| 接口 | 语义 |
| --- | --- |
| `useForm<T>(config, events?)` | 返回表单组件与独立 API。支持静态 FormConfig 或返回响应式配置的工厂结果，例如 ComputedRef |
| `getValues()` | 异步读取当前值，不触发校验。未填完的数据按部分字段处理 |
| `validateAndGetValues(): Promise<T \| undefined>` | 等待 validate，失败展示字段错误并返回 undefined，成功后读取 getValues。无提交副作用 |
| `setValues(partial)`、`resetForm()` | 异步局部回填、恢复初值并清理错误。切换记录先重置，不能用局部回填代替重置 |
| `updateSchema(patch)` | 仅用于局部例外。批量字段差异放入配置工厂 |
| `onSubmit(values)`、`onReset()` | 独立查询表单校验通过后提交。用户点击重置按钮后先重置再通知，程序直接调用 resetForm 不触发 onReset，防止重复刷新。业务回调可异步 |

项目默认布局、标签宽度等沿用应用适配器或统一默认值，字段数组放在 `schema`。在当前 Vben 中统一标签宽度可用 `commonConfig.labelWidth`。弹窗内表单默认隐藏独立提交按钮、关闭独立回车提交。查询表单在配置里显式开启所需交互。

**一个操作只走一条提交路径。** 弹窗确认事件调用校验取值，禁止再触发表单提交回调。Vben 的 `validateAndSubmitForm()` 会调用提交逻辑，不能用它实现纯校验取值。若支持回车确认，回车也经过同一个确认入口。

字段间变化用 `dependencies`。外部状态影响多个字段时由配置工厂用 `computed` 生成配置，封装监听变化并更新本实例，保留未变字段输入。普通布尔值快照不具备响应性。不要修改共享配置常量。隐藏字段可能保留值，泛型也不会过滤运行时属性，按接口契约投影 DTO。

### Modal

| 接口 | 语义 |
| --- | --- |
| `useModal<T>(config, events?)` | 返回弹窗组件与独立 API。配置放展示属性，事件放业务编排 |
| `open(data?)` | 每次替换上下文。无参明确清空旧数据，再调用底层 open。不要将原始列表行当作可编辑草稿 |
| `getData(): T \| undefined` | 返回本次上下文，无数据时为 undefined。由项目层区分无数据和原生空对象 |
| `setState(patch)` | 修改当前标题、按钮等临时状态 |
| `close()` | 异步请求关闭，遵守关闭拦截。被拒绝时保留上下文，实际关闭后清理本次数据 |
| `onOpened`、`onBeforeClose`、`onClosed` | 动画完成后初始化、关闭前处理、关闭动画结束后通知。支持异步业务处理 |
| `onConfirm` | 运行页面传入的同步或异步确认函数。成功与否均不自动关闭 |

#### 打开、提交与关闭的顺序

1. 打开时替换上下文，使上一次操作失效。原生 `open()` 不清空旧 payload。页面声明初始化事件时，在初始化完成前禁用确认，避免旧内容闪现。初始化失败时保持不可提交，允许取消或重试。
2. 页面在表单挂载后显式重置并按需回填。加载详情涉及异步请求时，在回填前核对本次打开的序号或取消过期请求。仅比较用户 id 无法区分连续两次打开同一用户。
3. 确认入口先检查本实例是否正在提交，再同步标记并锁定，随后等待业务回调。原生 onConfirm 不会自动等待 Promise，需要在封装的回调内处理异常和 finally。锁定期间允许业务代码主动关闭。
4. 保存失败保留输入。请求层处理通用错误，页面处理特殊业务错误，封装接住未处理的回调错误，避免重复提示或未处理的 Promise。finally 只释放本次锁，旧回调不得解锁新弹窗。
5. 保存成功后页面显式关闭并单独刷新列表。敏感值在确定允许关闭且表单仍挂载时清理，不能依赖 onClosed 时仍有表单实例。关闭动画结束后旧回调不得清掉下一次打开的数据。Modal 不负责重置任何 Form。

[完整使用示例](examples/user-management.md)和[实施验收](README.md)覆盖成功路径与主要异常分支。
