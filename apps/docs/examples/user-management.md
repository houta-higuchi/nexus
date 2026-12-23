# 用户管理页示例

本例使用[拟议的 Vben 封装](../form-and-modal.md)，仅适用于 Vben 应用。示例覆盖查询分页、新增、编辑、重置密码四个操作，展示同页编排。完整权限、状态列和其他操作以 [IAM 用户管理页](../../iam-admin/src/views/users/index.vue) 为准。下列文件是目标写法，当前分支尚无这些业务导出。

## 1. 页面与 API 之间的数据

以下为 `src/api/user/` 应提供的示例类型与方法签名。具体请求由本应用请求层实现。页面只使用具名方法。列表只展示部分字段，行数据已包含本例回填所需资料。

```ts
export interface UpdateUserInput {
  userName: string;
  name: string;
  email: string;
  phoneNumber: string;
}

export interface CreateUserInput extends UpdateUserInput {
  password: string;
}

export interface User {
  id: string;
  userName: string;
  name: string;
  email: string | null;
  phoneNumber: string | null;
}

export declare function getUserList(query: {
  page: number;
  pageSize: number;
  userName: string;
}): Promise<{ items: User[]; total: number }>;

export declare function createUser(input: CreateUserInput): Promise<void>;
export declare function updateUser(id: string, input: UpdateUserInput): Promise<void>;
export declare function resetUserPassword(id: string, input: { password: string }): Promise<void>;
```

`views/users/types.ts` 只放页面私有类型。新增与编辑共用表单，只有新增需要密码。

```ts
import type { UpdateUserInput } from '#/api/user';

export interface UserFormValues extends UpdateUserInput {
  password?: string;
}

export interface SearchValues {
  userName?: string;
}
```

## 2. 页面同级 config 目录

### search.ts

```ts
import type { FormConfig } from '#/hooks';

export const searchFormConfig = {
  layout: 'inline',
  showDefaultActions: true,
  submitOnEnter: true,
  schema: [
    { fieldName: 'userName', component: 'Input', label: '用户名', defaultValue: '' },
  ],
} satisfies FormConfig;
```

### columns.ts

```ts
import type { TableColumnsType } from 'ant-design-vue';
import type { User } from '#/api/user';

export const columns = [
  { title: '用户名', dataIndex: 'userName' },
  { title: '姓名', dataIndex: 'name' },
  { title: '邮箱', dataIndex: 'email' },
  { title: '操作', key: 'actions' },
] satisfies TableColumnsType<User>;
```

### password-form.ts

同一条密码规则供两份配置使用。两个 Form 各自持有输入值。服务端继续执行完整密码策略。

```ts
import type { FormConfig, FormSchema } from '#/hooks';
import { z } from '#/adapter/form';

export function getPasswordField(label: string): FormSchema {
  return {
    fieldName: 'password',
    component: 'InputPassword',
    label,
    componentProps: { autocomplete: 'new-password', maxlength: 128 },
    rules: z.string().min(15).max(128),
  };
}

export const passwordFormConfig = {
  schema: [getPasswordField('临时密码')],
} satisfies FormConfig;
```

### user-form.ts

新增、编辑只切换字段集合。页面传入响应式模式，配置工厂不访问弹窗或业务接口。

```ts
import type { Ref } from 'vue';
import type { FormConfig } from '#/hooks';
import { computed } from 'vue';
import { z } from '#/adapter/form';
import { getPasswordField } from './password-form';

export function getUserFormConfig(isEdit: Readonly<Ref<boolean>>) {
  return computed(() => ({
    layout: 'vertical',
    schema: [
      {
        fieldName: 'userName', label: '用户名', component: 'Input',
        rules: z.string().trim().min(1).max(256),
      },
      {
        fieldName: 'name', label: '姓名', component: 'Input',
        rules: z.string().trim().min(1).max(64),
      },
      ...(!isEdit.value ? [getPasswordField('初始密码')] : []),
      {
        fieldName: 'email', label: '邮箱', component: 'Input',
        defaultValue: '', componentProps: { maxlength: 256 },
      },
      {
        fieldName: 'phoneNumber', label: '手机号', component: 'Input',
        defaultValue: '', componentProps: { maxlength: 16 },
      },
    ],
  } satisfies FormConfig));
}
```

### user-modal.ts 和 password-modal.ts

```ts
// config/user-modal.ts
import type { ModalConfig } from '#/hooks';

export const userModalConfig = {
  title: '新增用户',
  confirmText: '保存',
  destroyOnClose: true,
} satisfies ModalConfig;
```

```ts
// config/password-modal.ts
import type { ModalConfig } from '#/hooks';

export const passwordModalConfig = {
  title: '重置密码',
  confirmText: '重置',
  destroyOnClose: true,
} satisfies ModalConfig;
```

## 3. index.vue

这里沿用已有管理页的 Ant Design Vue Table。两个弹窗直接在页面声明。新增清空查询并回首页，编辑保留已提交的查询条件和页码。列表请求失败由请求层提示，页面提供重试入口，保存成功提示独立显示。

```vue
<script setup lang="ts">
import type { UpdateUserInput, User } from '#/api/user';
import type { SearchValues, UserFormValues } from './types';

import { onMounted, ref } from 'vue';
import { Page } from '@vben/common-ui';
import { Button, Space, Table, message } from 'ant-design-vue';

import { createUser, getUserList, resetUserPassword, updateUser } from '#/api/user';
import { useForm, useModal } from '#/hooks';
import { columns } from './config/columns';
import { passwordFormConfig } from './config/password-form';
import { passwordModalConfig } from './config/password-modal';
import { searchFormConfig } from './config/search';
import { getUserFormConfig } from './config/user-form';
import { userModalConfig } from './config/user-modal';

// 查询
const appliedUserName = ref('');
const [SearchForm, searchFormApi] = useForm<SearchValues>(searchFormConfig, {
  onSubmit: handleSearch,
  onReset: () => handleSearch({}),
});

async function handleSearch(values: SearchValues) {
  appliedUserName.value = values.userName?.trim() ?? '';
  await loadUsers(1);
}

// 列表
const rows = ref<User[]>([]);
const page = ref(1);
const pageSize = 20;
const total = ref(0);
const loading = ref(false);
const loadFailed = ref(false);
let requestId = 0;

async function loadUsers(current = page.value) {
  const id = ++requestId;
  page.value = current;
  loading.value = true;
  loadFailed.value = false;
  try {
    const result = await getUserList({
      page: current, pageSize, userName: appliedUserName.value,
    });
    if (id !== requestId) return;
    rows.value = result.items;
    total.value = result.total;
  } catch {
    if (id !== requestId) return;
    rows.value = [];
    total.value = 0;
    loadFailed.value = true;
  } finally {
    if (id === requestId) loading.value = false;
  }
}

// 新增与编辑
const isEdit = ref(false);
const [UserForm, userFormApi] = useForm<UserFormValues>(getUserFormConfig(isEdit));
const [UserModal, userModalApi] = useModal<User>(userModalConfig, {
  onOpened: handleUserOpened,
  onConfirm: handleUserSave,
  onBeforeClose: async () => {
    await userFormApi.resetForm();
    return true;
  },
});

function handleCreateUser() {
  isEdit.value = false;
  userModalApi.setState({ title: '新增用户' });
  userModalApi.open();
}

function handleEditUser(user: User) {
  isEdit.value = true;
  userModalApi.setState({ title: '编辑用户' });
  userModalApi.open(user);
}

async function handleUserOpened() {
  await userFormApi.resetForm();
  const user = userModalApi.getData();
  if (!user) return;
  await userFormApi.setValues({
    userName: user.userName, name: user.name,
    email: user.email ?? '', phoneNumber: user.phoneNumber ?? '',
  });
}

async function handleUserSave() {
  const user = userModalApi.getData();
  const values = await userFormApi.validateAndGetValues();
  if (!values) return;

  const profile: UpdateUserInput = {
    userName: values.userName.trim(), name: values.name.trim(),
    email: values.email ?? '', phoneNumber: values.phoneNumber ?? '',
  };
  if (user) {
    await updateUser(user.id, profile);
  } else {
    if (!values.password) return;
    await createUser({ ...profile, password: values.password });
  }

  await userModalApi.close();
  message.success(user ? '用户已更新' : '用户已新增');
  if (user) {
    await loadUsers();
  } else {
    await searchFormApi.resetForm();
    await handleSearch({});
  }
}

// 重置密码
const [PasswordForm, passwordFormApi] = useForm<{ password: string }>(passwordFormConfig);
const [PasswordModal, passwordModalApi] = useModal<Pick<User, 'id' | 'userName'>>(
  passwordModalConfig,
  {
    onOpened: async () => { await passwordFormApi.resetForm(); },
    onConfirm: handlePasswordSave,
    onBeforeClose: async () => {
      await passwordFormApi.resetForm();
      return true;
    },
  },
);

function handleResetPassword(user: User) {
  passwordModalApi.setState({ title: '重置密码 · ' + user.userName });
  passwordModalApi.open({ id: user.id, userName: user.userName });
}

async function handlePasswordSave() {
  const user = passwordModalApi.getData();
  if (!user) return;
  const values = await passwordFormApi.validateAndGetValues();
  if (!values) return;
  await resetUserPassword(user.id, { password: values.password });
  await passwordModalApi.close();
  message.success('密码已重置');
  await loadUsers();
}

onMounted(() => loadUsers());
</script>

<template>
  <Page>
    <SearchForm />
    <Button type="primary" @click="handleCreateUser">新增用户</Button>
    <Button v-if="loadFailed" @click="loadUsers()">重新加载列表</Button>
    <Table
      row-key="id"
      :columns="columns"
      :data-source="rows"
      :loading="loading"
      :pagination="{ current: page, pageSize, total, showSizeChanger: false }"
      @change="(p) => loadUsers(p.current)"
    >
      <template #bodyCell="{ column, record }">
        <Space v-if="column.key === 'actions'">
          <Button type="link" @click="handleEditUser(record as User)">编辑</Button>
          <Button type="link" @click="handleResetPassword(record as User)">重置密码</Button>
        </Space>
      </template>
    </Table>
    <UserModal>
      <UserForm />
    </UserModal>
    <PasswordModal>
      <p>所有设备将退出登录，用户下次登录时必须更换密码。已锁定的账号需另行解锁。</p>
      <PasswordForm />
    </PasswordModal>
  </Page>
</template>
```

## 4. 阅读检查

- 关闭编辑再新增时，模式、弹窗上下文和表单值分别更新。编辑 DTO 只含资料字段，即使隐藏字段仍有值也不会发送密码。
- 搜索框输入到一半时翻页仍使用上次提交的条件。按钮重置触发 onReset，程序调用 resetForm 只重置字段，新增后仅刷新一次。
- 重置密码只操作 passwordFormApi。若以后增加分配角色，简单多选照此同页组装，只有独立复杂流程才提取组件。
- 示例没有异步详情请求。若改为按 id 读取详情，需要增加过期请求保护及失败时禁止确认，见[生命周期约定](../form-and-modal.md)。
