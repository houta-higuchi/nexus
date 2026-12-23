# IAM 用户管理页示例

以下片段摘自[用户管理页](../../iam-admin/src/views/users/index.vue)。页面直接使用本应用的 [useForm 和 useModal](../form-and-modal.md)。查询表单独立运行，新增与编辑共用一组实例，重置密码和分配角色各有自己的表单与弹窗。

## 搜索后修改输入，再翻页

```ts
const filter = ref('');
const [SearchForm, searchFormApi] = useForm<{ userName?: string }>(searchFormConfig, {
  onSubmit: handleSearch,
  onReset: handleSearch,
});

function handleSearch({ userName }: { userName?: string } = {}) {
  filter.value = userName?.trim() ?? '';
  return loadUsers();
}
```

[查询配置](../../iam-admin/src/views/users/config/search.ts)开启搜索和重置按钮。查询输入由 Form 持有，提交或点击重置后才应用新条件。页面挂载时加载一次，翻页调用 `loadUsers(p.current)` 并沿用已提交条件。每次读取递增 `requestId`，只有最新请求能更新列表、错误或加载状态。发起查询时记录目标页 `targetPage`，`page` 随结果更新。若写入期间用户已搜索或翻页，行操作成功后刷新最新条件与目标页。只有原查询未改变且删除的是该页最后一行时才回退。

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
  if (!user) {
    await searchFormApi.resetForm();
    filter.value = '';
  }
  await loadUsers(user ? targetPage : 1, 'refresh');
}
```

邮箱和手机号可留空，格式校验与 IAM 保持一致，保留域名 `@nexus.invalid` 不可使用。校验失败不会写入。写入失败时弹窗保留输入并展示一次错误，确认按钮恢复后可重试。写入成功后，新增清空筛选并回到首页，编辑保留条件和页码。若随后读取失败，页面提示“操作已成功，列表刷新失败，请重试读取。”点击“重试读取”只查询当前页。

[用户 API](../../iam-admin/src/api/user/index.ts)在发出请求前再次选取允许的字段。编辑只发 `email`、`name`、`phoneNumber` 和 `userName`，新增额外发送 `password`。重置密码使用[独立表单](../../iam-admin/src/views/users/config/password-form.ts)，`resetUserPassword(user.id, values)` 只给目标用户发送临时密码。两个表单复用字段定义，各自维护输入和错误。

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

每次重试都会重新打开，产生新的 `scope`。即使先后打开同一用户，迟到的响应也无法覆盖本次选项。读取成功后，[角色配置](../../iam-admin/src/views/users/config/role-form.ts)展示选项，表单回填用户已有角色。读取失败时保留错误并重新抛出，弹窗继续禁止确认，避免把失败当作空角色列表提交。

[页面测试](../../iam-admin/tests/users.test.mjs)覆盖上述操作，以及权限、启停、解锁、强制下线和软删除。[请求测试](../../iam-admin/tests/users-api.test.mjs)检查多余字段被过滤、空列表和拒绝响应可区分。执行方式见[开发指南](../README.md)。
