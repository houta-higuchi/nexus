# Vben 业务页面编码约定

仅供使用 Vben 的应用。SSO 和其他非 Vben 应用不适用。见[方案和实施状态](README.md)。

## 从要修改的内容选择文件

以下为单个应用的目标结构，按需建文件，不预建空目录。

```text
src/
├── api/user/
│   ├── index.ts                  # getUserList、createUser、updateUser
│   └── types.ts                  # User、CreateUserInput、UpdateUserInput
├── hooks/                        # 应用级 useForm、useModal 的导出入口
└── views/users/
    ├── index.vue                 # 业务入口与操作编排
    ├── config/
    │   ├── search.ts             # searchFormConfig
    │   ├── columns.ts            # columns
    │   ├── user-form.ts          # userFormConfig 或 getUserFormConfig
    │   ├── user-modal.ts         # userModalConfig
    │   ├── password-form.ts
    │   └── password-modal.ts
    ├── types.ts                  # UserFormValues 等页面私有类型
    ├── components/               # 具有独立业务流程的私有组件
    └── hooks/                    # 有复用或独立状态管理价值时才建
```

| 改动 | 归属 | 边界 |
| --- | --- | --- |
| 加字段、改标签、校验、显隐或布局 | `config/*-form.ts` | 用 `satisfies FormConfig` 检查对象，保留 schema 数组的类型推断 |
| 改宽度、默认标题、按钮文字 | `config/*-modal.ts` | 一次性标题切换可由页面调用 `setState` |
| 改保存顺序、刷新策略、操作权限展示 | `index.vue` | 使用具名事件，模板中避免长表达式 |
| 改请求路径、HTTP 方法、响应解包 | `src/api/` 与已有请求层 | 不操作组件，不为一次调用增加 Service |
| 改重复使用的复杂 DTO 转换 | 就近提取纯函数 | 一次性字段选择留在处理函数，不强制 Mapper |
| 改通用交互默认值 | 本应用 hooks 或现有适配器 | 保留 Vben 能力，不跨应用引用 |

## 页面阅读顺序

先放类型和导入、页面共享状态，再按查询、列表、新增与编辑、重置密码等业务分区，最后放页面生命周期。每区就近放组件声明、局部状态和处理函数。简单页面无需分区注释。

- 组件用 `UserForm`、`UserModal`，实例用 `userFormApi`、`userModalApi`。多个实例以业务命名，避免 `form1`、`modalApi2`。
- 交互用 `handleEditUser`、`handleUserSave`，数据加载用 `loadUsers`。接口使用 `getUserList`、`createUser` 等业务动词。
- 一个页面允许多个弹窗直接组合。普通保存、删除、打开和刷新留在页面。独立组件用 `RoleAssignment.vue` 等业务名称，父页面负责传入上下文、响应结果。
- 真实复用、独立复杂状态、轮询或订阅生命周期、输入输出清晰且可显著降低理解成本时再抽 hook。组件先就近维护，跨页复用后才考虑提升到应用级目录。

## 查询、表格和选项

普通列表用查询 Form 和外置列配置，按钮与复杂单元格用 Vue 插槽。复用现有表格或 `#/adapter/vxe-table`，不再提供 `useTable`。代理分页与页面加载只选一个入口，避免自动查询和手动挂载重复请求。分页使用已提交的条件，输入中的查询草稿由 Form 管理。

静态选项直接配置。普通远程选项由 `ApiSelect` 加载，配置只声明来源和映射。例如部门选择字段可使用以下配置片段。

```ts
const departmentField = {
  fieldName: 'departmentId',
  label: '所属部门',
  component: 'ApiSelect',
  componentProps: {
    api: getDepartmentList,
    labelField: 'name',
    valueField: 'id',
  },
} satisfies FormSchema;
```

已有数据或需要参与业务计算时，页面将选项传给配置工厂。频繁复用或复杂选择流程可封装为业务选择器。若空选项会导致覆盖已有授权等后果，必须区分加载失败与合法空结果。由页面或专用组件明确管理失败、重试与提交条件，不能仅依赖默认下拉行为。

## 评审时问三个问题

1. 改一个字段的校验是否只需要查看字段配置？
2. 在页面对应分区能否读出打开、提交和成功后的业务顺序？
3. 删除某个弹窗是否会破坏另一个弹窗的输入、错误或提交状态？

对照[用户管理示例](examples/user-management.md)检查这些边界。无需统计行数。
