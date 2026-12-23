<script setup lang="ts">
import type { UpdateUserInput, User } from '#/api/user';
import type { ModalScope } from '#/hooks';

import { computed, onMounted, ref } from 'vue';

import { useAccessStore } from '@vben/stores';
import { Page } from '@vben/common-ui';
import {
  Alert, Button, Card, Popconfirm, Space, Table, Tag,
} from 'ant-design-vue';

import {
  createUser, deleteUser, forceLogoutUser, getRoleNames, getUserList, resetUserPassword,
  setUserActive, setUserRoles, unlockUser, updateUser,
} from '#/api/user';
import { useForm, useModal } from '#/hooks';

import { columns } from './config/columns';
import { editUserTitle, passwordModalConfig, roleModalConfig, userModalConfig } from './config/modals';
import { passwordFormConfig } from './config/password-form';
import { getRoleFormConfig } from './config/role-form';
import { searchFormConfig } from './config/search';
import { getUserFormConfig } from './config/user-form';

const access = useAccessStore();

// 查询
const filter = ref('');
const [SearchForm, searchFormApi] = useForm<{ userName?: string }>(searchFormConfig, {
  onSubmit: handleSearch,
  onReset: handleSearch,
});

function handleSearch({ userName }: { userName?: string } = {}) {
  filter.value = userName?.trim() ?? '';
  return loadUsers();
}

// 列表与行操作
const rows = ref<User[]>([]);
const page = ref(1);
const total = ref(0);
const pageSize = 20;
const loading = ref(false);
const savingRow = ref(false);
const loadError = ref('');
const actionError = ref('');
let requestId = 0;
let targetPage = 1;

async function loadUsers(number = 1, source: 'query' | 'refresh' = 'query') {
  const id = ++requestId;
  targetPage = number;
  loading.value = true;
  loadError.value = '';
  actionError.value = '';
  try {
    const result = await getUserList({ page: number, pageSize, userName: filter.value });
    if (id !== requestId) return;
    rows.value = result.items;
    page.value = number;
    total.value = result.total;
  } catch (e) {
    if (id !== requestId) return;
    rows.value = [];
    total.value = 0;
    page.value = number;
    loadError.value = source === 'refresh'
      ? '操作已成功，列表刷新失败，请重试读取。'
      : (e as Error).message;
  } finally {
    if (id === requestId) loading.value = false;
  }
}

async function handleRowAction(write: () => Promise<void>, action?: 'delete') {
  if (savingRow.value) return;
  const originalQuery = requestId;
  const deletingLast = action === 'delete' && !loading.value && rows.value.length === 1;
  savingRow.value = true;
  try {
    await write();
    // 写入期间可能已搜索或翻页，只有原查询仍有效时才能回退。
    const next = deletingLast && originalQuery === requestId ? targetPage - 1 : targetPage;
    await loadUsers(Math.max(1, next), 'refresh');
  } catch (e) {
    actionError.value = (e as Error).message;
  } finally {
    savingRow.value = false;
  }
}

// 新增与编辑
const editing = ref(false);
const userReady = ref(false);
const userError = ref('');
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

async function handleUserOpened(scope: ModalScope<User>) {
  await userFormApi.resetForm();
  if (!scope.isCurrent()) return;
  const user = scope.getData();
  if (user) {
    await userFormApi.setValues({
      email: user.email ?? '',
      name: user.name,
      phoneNumber: user.phoneNumber ?? '',
      userName: user.userName,
    });
  }
  if (scope.isCurrent()) userReady.value = true;
}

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

// 重置密码
const passwordReady = ref(false);
const passwordError = ref('');
const [PasswordForm, passwordFormApi] = useForm<{ password: string }>(passwordFormConfig);
const [PasswordModal, passwordModalApi] = useModal<User>(passwordModalConfig, {
  async onOpened(scope) {
    await passwordFormApi.resetForm();
    if (scope.isCurrent()) passwordReady.value = true;
  },
  onBeforeClose: () => passwordFormApi.resetForm(),
  onConfirm: handlePasswordSave,
});

function handleResetPassword(user: User) {
  passwordReady.value = false;
  passwordError.value = '';
  passwordModalApi.setState({ title: `${passwordModalConfig.title} · ${user.userName}` });
  passwordModalApi.open(user);
}

async function handlePasswordSave(scope: ModalScope<User>) {
  passwordError.value = '';
  const values = await passwordFormApi.validateAndGetValues();
  const user = scope.getData();
  if (!user || !values || !scope.isCurrent()) return;
  try {
    await resetUserPassword(user.id, values);
  } catch (e) {
    if (scope.isCurrent()) passwordError.value = (e as Error).message;
    return;
  }
  if (!scope.isCurrent()) return;
  await scope.close();
  await loadUsers(targetPage, 'refresh');
}

// 分配角色
const roleOptions = ref<string[]>([]);
const roleReady = ref(false);
const roleError = ref('');
const [RoleForm, roleFormApi] = useForm<{ roles: string[] }>(
  computed(() => getRoleFormConfig(roleOptions.value)),
);
const [RoleModal, roleModalApi] = useModal<User>(roleModalConfig, {
  onOpened: loadRoles,
  onConfirm: handleRoleSave,
});

function handleAssignRoles(user: User) {
  roleReady.value = false;
  roleError.value = '';
  roleModalApi.setState({ title: `${roleModalConfig.title} · ${user.userName}` });
  roleModalApi.open(user);
}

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

async function handleRoleSave(scope: ModalScope<User>) {
  roleError.value = '';
  const values = await roleFormApi.validateAndGetValues();
  const user = scope.getData();
  if (!user || !values || !scope.isCurrent()) return;
  try {
    await setUserRoles(user.id, values);
  } catch (e) {
    if (scope.isCurrent()) roleError.value = (e as Error).message;
    return;
  }
  if (!scope.isCurrent()) return;
  await scope.close();
  await loadUsers(targetPage, 'refresh');
}

onMounted(() => loadUsers());
</script>

<template>
  <Page>
    <Card title="用户管理">
      <template #extra>
        <Button type="primary" :disabled="savingRow" @click="handleEditUser()">新增用户</Button>
      </template>
      <SearchForm />
      <Alert v-if="loadError" type="error" class="mb-4" :message="loadError">
        <template #action>
          <Button size="small" @click="loadUsers(page)">重试读取</Button>
        </template>
      </Alert>
      <Alert v-if="actionError" type="error" class="mb-4" :message="actionError" />
      <Table row-key="id" :loading="loading" :data-source="rows" :columns="columns"
        :scroll="{ x: 1120 }" :pagination="{ current: page, pageSize, total, showSizeChanger: false }"
        @change="(p) => loadUsers(p.current)">
        <template #bodyCell="{ column, record, text }">
          <template v-if="column.key === 'status'">
            <Tag :color="record.isActive ? 'green' : 'default'">
              {{ record.isActive ? '启用' : '停用' }}
            </Tag>
            <Tag v-if="record.isLocked" color="orange">已锁定</Tag>
          </template>
          <template v-else-if="column.key === 'roles'">{{ record.roles.join('、') || '—' }}</template>
          <Space v-else-if="column.key === 'actions'">
            <Button type="link" size="small" :disabled="savingRow" @click="handleEditUser(record as User)">编辑</Button>
            <Button v-if="access.accessCodes.includes('IAM.Roles')" type="link" size="small"
              :disabled="savingRow" @click="handleAssignRoles(record as User)">分配角色</Button>
            <Popconfirm :title="record.isActive ? '停用并退出所有设备？' : '重新启用此用户？'"
              @confirm="handleRowAction(() => setUserActive(record.id, { isActive: !record.isActive }))">
              <Button type="link" size="small" :disabled="savingRow">{{ record.isActive ? '停用' : '启用' }}</Button>
            </Popconfirm>
            <Popconfirm v-if="record.isLocked" title="解除登录锁定？"
              @confirm="handleRowAction(() => unlockUser(record.id))">
              <Button type="link" size="small" :disabled="savingRow">解锁</Button>
            </Popconfirm>
            <Button type="link" size="small" :disabled="savingRow"
              @click="handleResetPassword(record as User)">重置密码</Button>
            <Popconfirm :title="`强制 ${record.userName} 的所有设备下线？`"
              @confirm="handleRowAction(() => forceLogoutUser(record.id))">
              <Button type="link" size="small" danger :disabled="savingRow">强制下线</Button>
            </Popconfirm>
            <Popconfirm title="删除此用户并退出所有设备？" @confirm="handleRowAction(() => deleteUser(record.id), 'delete')">
              <Button type="link" size="small" danger :disabled="savingRow">删除</Button>
            </Popconfirm>
          </Space>
          <template v-else-if="String(column.dataIndex).endsWith('Time')">
            {{ text ? new Date(text).toLocaleString() : '—' }}
          </template>
        </template>
      </Table>
    </Card>
    <PasswordModal>
      <Alert v-if="passwordError" type="error" :message="passwordError" />
      <p class="mb-4">所有设备将退出登录，用户下次登录时必须更换密码。已锁定的账号需另行解锁。</p>
      <div v-show="passwordReady"><PasswordForm /></div>
    </PasswordModal>
    <RoleModal>
      <Alert v-if="roleError" type="error" class="mb-4" :message="roleError" />
      <Button v-if="!roleReady && roleError" @click="handleRetryRoles">重新加载角色</Button>
      <p v-else-if="!roleReady">正在加载角色…</p>
      <div v-show="roleReady"><RoleForm /></div>
    </RoleModal>
    <UserModal>
      <Alert v-if="userError" type="error" class="mb-4" :message="userError" />
      <div v-show="userReady"><UserForm /></div>
    </UserModal>
  </Page>
</template>
