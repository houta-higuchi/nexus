# IAM 用户管理页示例

[用户管理页](../../iam-admin/src/views/users/index.vue)使用本应用的 [Grid 适配器](../../iam-admin/src/adapter/vxe-table.ts)查询用户。新增与编辑共用一组 [useForm 和 useModal](../form-and-modal.md) 实例，重置密码和分配角色各有一组。以下片段均摘自该页。

## 配置查询、分页和列

`useVbenVxeGrid<User>` 返回 `[UserGrid, gridApi]`。`formOptions` 接收[查询配置](../../iam-admin/src/views/users/config/search.ts)（`satisfies FormConfig`）。`gridOptions` 用 `satisfies VxeTableGridOptions<User>` 检查，按用户 ID 标识行，每页固定 20 条。

```ts
columns,
rowConfig: { keyField: 'id' },
pagerConfig: {
  pageSize: 20,
  layouts: ['Total', 'PrevPage', 'Number', 'NextPage'],
  slots: { total: 'pageSummary' },
},
```

[列配置](../../iam-admin/src/views/users/config/columns.ts)用 `VxeTableGridColumns<User>` 约束回调的行类型。VXE 的 `field` 默认允许任意字符串，因此本地 `UserColumn` 将它收窄为可选的 `keyof User`，并用 `satisfies UserColumn[]` 检查列配置。状态和操作等纯插槽列可省略字段名。宽表可横向浏览。`<UserGrid>` 中的 `#pageSummary` 展示总数与页码，`#status` 展示启停与锁定状态，`#actions` 组合权限判断、按钮和确认框。角色列通过 `slots: { default: 'roles' }` 对应以下插槽。

```vue
<template #roles="{ row }">{{ row.roles.join('、') || '—' }}</template>
```

## 搜索后修改输入，再翻页

Grid 自动读取第 1 页。点击搜索或按回车提交 `alex` 时只查询一次，回到首页。再输入 `brian` 而不提交，翻到第 2 页仍查 `alex`。重置查询同时清空输入与提交值，只读一次第 1 页。

`proxyConfig.ajax.beforeQuery` 读取最近提交的用户名，去掉首尾空白，按 Grid 的目标页调用 [getUserList](../../iam-admin/src/api/user/index.ts)。

```ts
while (id === requestId) {
  const read = getUserList({ page, pageSize, userName: userName?.trim() ?? '' });
  const { total } = await read;
  if (id !== requestId) return false;
  const lastPage = Math.ceil(total / pageSize);
  // VXE 只会修正越界页码。仅在有数据且页码严格减小时补读。
  if (lastPage > 0 && lastPage < page) {
    page = lastPage;
    await gridApi.grid.setCurrentPage(page);
    continue;
  }
  reads.set(params, read);
  return true;
}
return false;
```

## 只显示最新查询的结果

试点发现，在 `ajax.query` 等待网络响应时，VXE 会忽略后续查询。因此页面在 `beforeQuery` 等待读取完成。每次请求递增 `requestId`，旧请求无论成功或失败，代理都返回 `false`。最新请求成功后，页面以 `params` 为键把请求存入 `WeakMap`，`query: (params) => reads.get(params)!` 复用同一次读取，由适配器映射 `items` 和 `total`。

只有最新请求能结束加载。行操作的写锁在写入结束时释放。加载中由 Grid 的 `loading` 禁用行操作，仍可搜索和翻页。新查询完成后，即使旧刷新仍未返回，也可编辑和新增。

最新读取失败时清空旧行，隐藏总数和空结果提示，保留目标页。普通读取失败且服务端消息为空或只有空白时显示“用户列表读取失败，请重试。”`gridApi.query` 和 `reload` 会捕获异常，因此页面在代理中判断读取是否成功。

## 写入成功后刷新哪一页

| 操作 | 刷新规则 |
| --- | --- |
| 新增 | 清空输入和已提交值，用 `gridApi.reload({ refresh: true })` 回首页 |
| 编辑、重置密码、分配角色、启停、解锁、强制下线 | 用 `gridApi.query({ refresh: true })` 刷新最新已提交条件和目标页，包括尚在加载的页 |
| 删除 | 发起时已加载、只有一行、页码大于 1，且写入期间 `requestId` 未变，才先 `setCurrentPage(page - 1)` 再查询一次。其他情况直接刷新最新目标页 |

编辑用户名可能使用户不再符合筛选条件。例如第 2 页的唯一用户改名后，原页返回空列表，总数降到 20。VXE 只会修正页码，因此页面在 `beforeQuery` 通过 `setCurrentPage` 切到第 1 页并按已提交条件补读。仅当总数大于零且最后有效页小于请求页时才补读，页码严格递减。正常查询、零结果和已回到有效页的删除都无需补读。每次等待后检查请求序号，迟到的响应不能改动新查询。补读失败后重试修正后的页码。

`refresh: true` 让代理在读取失败时提示“操作已成功，列表刷新失败，请重试读取。”点击“重试读取”调用 `gridApi.query()`，按失败时的条件和页码重读，不再提交写入。新查询会清除旧错误和重试入口。

## 从编辑切换到新增

```ts
const [UserForm, userFormApi] = useForm<UpdateUserInput & { password?: string }>(
  computed(() => getUserFormConfig(editing.value)),
);
const [UserModal, userModalApi] = useModal<User>(userModalConfig, {
  onOpened: handleUserOpened,
  onConfirm: handleUserSave,
  onBeforeClose: () => userFormApi.resetForm(),
});

function handleEditUser(user?: User) {
  editing.value = !!user;
  userError.value = '';
  userReady.value = false;
  userModalApi.setState({ title: user ? editUserTitle : userModalConfig.title });
  userModalApi.open(user);
}
```

[弹窗配置](../../iam-admin/src/views/users/config/modals.ts)提供各操作的标题，页面在重置密码和分配角色时追加用户名。新增调用 `handleEditUser()`，传给 `open` 的上下文为 `undefined`。[配置工厂](../../iam-admin/src/views/users/config/user-form.ts)只在新增时加入初始密码。编辑传入用户行，`handleUserOpened` 先重置表单，再确认本次操作仍有效，最后回填资料。模板用 `v-show` 保持表单挂载，准备完成后才展示。关闭前清理输入。

## 按操作选取请求字段

```ts
async function handleUserSave(scope: ModalScope<User>) {
  userError.value = '';
  const values = await userFormApi.validateAndGetValues();
  if (!values || !scope.isCurrent()) return;
  const user = scope.getData();
  const { email, name, phoneNumber, userName, password } = values;
  const profile = { email, name, phoneNumber, userName };
  try {
    if (user) await updateUser(user.id, profile);
    else if (password) await createUser({ ...profile, password });
    else return;
  } catch (e) {
    if (scope.isCurrent()) userError.value = (e as Error).message;
    return;
  }
  if (!scope.isCurrent()) return;
  await scope.close();
  if (user) return gridApi.query({ refresh: true });
  await gridApi.formApi.resetForm();
  gridApi.formApi.setLatestSubmissionValues({ userName: '' });
  await gridApi.reload({ refresh: true });
}
```

邮箱和手机号可留空，格式校验与 IAM 保持一致，保留域名 `@nexus.invalid` 不可使用。校验失败不会写入。写入失败时弹窗保留输入并展示一次错误，确认按钮恢复后可重试。写入成功先关闭弹窗，再刷新列表。

[用户 API](../../iam-admin/src/api/user/index.ts)在发出请求前再次选取允许的字段。编辑只发 `email`、`name`、`phoneNumber` 和 `userName`，新增额外发送 `password`。重置密码使用[单独的弹窗表单](../../iam-admin/src/views/users/config/password-form.ts)，`resetUserPassword(user.id, values)` 只给目标用户发送临时密码。两个表单复用字段定义，各自维护输入和错误。

## 角色加载失败后重试

```ts
function handleRetryRoles() {
  const user = roleModalApi.getData();
  if (user) handleAssignRoles(user);
}

async function loadRoles(scope: ModalScope<User>) {
  try {
    await roleFormApi.resetForm();
    const user = scope.getData();
    if (!scope.isCurrent() || !user) return;
    const options = await getRoleNames();
    if (!scope.isCurrent()) return;
    roleOptions.value = options;
    await roleFormApi.setValues({ roles: [...user.roles] });
    if (scope.isCurrent()) roleReady.value = true;
  } catch (e) {
    if (scope.isCurrent()) roleError.value = (e as Error).message;
    // 由 Modal 保持禁止确认，重试时重新初始化本次授权。
    throw e;
  }
}
```

访问页面需要 `IAM.Users`。没有 `IAM.Roles` 时仍可查看角色，无法分配。每次重试都会重新打开弹窗，产生新的 `scope`。即使先后打开同一用户，迟到的响应也无法覆盖本次选项。读取成功后，[角色配置](../../iam-admin/src/views/users/config/role-form.ts)展示选项，表单回填用户已有角色。读取失败时保留错误并重新抛出，弹窗继续禁止确认，避免把失败当作空角色列表提交。

[页面测试](../../iam-admin/tests/users.test.mjs)覆盖上述操作，以及权限、启停、解锁、强制下线和软删除。[请求测试](../../iam-admin/tests/users-api.test.mjs)检查多余字段被过滤、空列表和拒绝响应可区分。执行方式见[开发指南](../README.md)。
