<script setup lang="ts">
import type { VxeTableGridOptions } from '#/adapter/vxe-table';
import type { Organization } from '#/api/organization';
import type { UpdateUserInput, User } from '#/api/user';
import type { ModalScope } from '#/hooks';

import { computed, ref } from 'vue';

import { useAccessStore } from '@vben/stores';
import { Page } from '@vben/common-ui';
import {
  Alert, Button, Card, Popconfirm, Space, Tag,
} from 'ant-design-vue';

import { getMembership, getOrganizations, setMembership } from '#/api/organization';
import { useVbenVxeGrid } from '#/adapter/vxe-table';
import {
  createUser, deleteUser, forceLogoutUser, getRoleNames, getUserList, resetUserPassword,
  setUserActive, setUserRoles, unlockUser, updateUser,
} from '#/api/user';
import { useForm, useModal } from '#/hooks';

import { membershipForm, membershipModal } from './config/membership';
import { columns } from './config/columns';
import { editUserTitle, passwordModalConfig, roleModalConfig, userModalConfig } from './config/modals';
import { passwordFormConfig } from './config/password-form';
import { getRoleFormConfig } from './config/role-form';
import { searchFormConfig } from './config/search';
import { getUserFormConfig } from './config/user-form';

const access = useAccessStore();

// 查询与分页
const loadError = ref('');
const actionError = ref('');
let requestId = 0;
// VXE 在 ajax.query 等待期间会忽略后续查询。在 beforeQuery 等待网络，
// 仅放行最新成功请求，query 将同一结果交给适配器映射。
const reads = new WeakMap<object, ReturnType<typeof getUserList>>();
const [UserGrid, gridApi] = useVbenVxeGrid<User>({
  formOptions: searchFormConfig,
  // 只遮住表体，读取期间仍可提交查询和翻页。
  gridClass: 'before:pointer-events-none',
  gridOptions: {
    columns,
    rowConfig: { keyField: 'id' },
    pagerConfig: {
      pageSize: 20,
      layouts: ['Total', 'PrevPage', 'Number', 'NextPage'],
      slots: { total: 'pageSummary' },
    },
    proxyConfig: {
      ajax: {
        async beforeQuery(params, options?: { refresh?: boolean }) {
          const id = ++requestId;
          const { userName } = gridApi.formApi.getLatestSubmissionValues();
          gridApi.setLoading(true);
          loadError.value = '';
          actionError.value = '';
          const { pageSize } = params.page;
          let page = params.page.currentPage;
          try {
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
          } catch (error) {
            if (id !== requestId) return false;
            gridApi.grid.loadData([]);
            loadError.value = options?.refresh
              ? '操作已成功，列表刷新失败，请重试读取。'
              : (error as Error).message.trim() || '用户列表读取失败，请重试。';
            return false;
          } finally {
            if (id === requestId) gridApi.setLoading(false);
          }
        },
        query: (params) => reads.get(params)!,
      },
    },
  } satisfies VxeTableGridOptions<User>,
});

// 行操作
const savingRow = ref(false);
const loading = gridApi.useStore((state) => state.gridOptions?.loading);
const rowDisabled = computed(() => savingRow.value || loading.value);

async function handleRowAction(write: () => Promise<void>, action?: 'delete') {
  if (rowDisabled.value) return;
  const originalQuery = requestId;
  const grid = gridApi.grid;
  const page = grid.getCurrentPage();
  const deletingLast = action === 'delete' && page > 1 && grid.getProxyInfo()?.data.length === 1;
  savingRow.value = true;
  try {
    await write();
  } catch (e) {
    actionError.value = (e as Error).message;
    return;
  } finally {
    savingRow.value = false;
  }
  // 写入期间可能已搜索或翻页，只有原查询仍有效时才能回退。
  if (deletingLast && originalQuery === requestId) await grid.setCurrentPage(page - 1);
  await gridApi.query({ refresh: true });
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
  if (user) return gridApi.query({ refresh: true });
  await gridApi.formApi.resetForm();
  gridApi.formApi.setLatestSubmissionValues({ userName: '' });
  await gridApi.reload({ refresh: true });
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
  await gridApi.query({ refresh: true });
}

// 组织任职
const membershipNodes = ref<Organization[]>([]);
const membershipError = ref('');
const membershipReady = ref(false);
let membershipVersion = 0;
const [MembershipForm, membership] = useForm<{ primaryId?: string; secondaryIds?: string[] }>(
  computed(() => membershipForm(membershipNodes.value)),
);
const [MembershipModal, assignments] = useModal<User>(membershipModal, {
  async onOpened(scope) {
    try {
      await membership.resetForm();
      const user = scope.getData();
      if (!user || !scope.isCurrent()) return;
      const [nodes, value] = await Promise.all([getOrganizations(), getMembership(user.id)]);
      if (!scope.isCurrent()) return;
      membershipNodes.value = nodes;
      membershipVersion = value.version;
      await membership.setValues({
        primaryId: value.primaryId ?? undefined,
        secondaryIds: value.organizationIds.filter(id => id !== value.primaryId),
      });
      if (scope.isCurrent()) membershipReady.value = true;
    } catch (error) {
      if (scope.isCurrent()) membershipError.value = (error as Error).message;
      throw error;
    }
  },
  async onConfirm(scope) {
    const values = await membership.validateAndGetValues();
    const user = scope.getData();
    if (!values || !user || !scope.isCurrent()) return;
    const primaryId = values.primaryId || null;
    const secondary = values.secondaryIds ?? [];
    if (secondary.length && (!primaryId || secondary.includes(primaryId))) {
      membershipError.value = '有兼职时请选择主组织，主组织不能同时作为兼职组织。';
      return;
    }
    try {
      await setMembership(user.id, {
        organizationIds: primaryId ? [primaryId, ...secondary] : [],
        primaryId,
        version: membershipVersion,
      });
    } catch (error) {
      if (scope.isCurrent()) membershipError.value = (error as Error).message;
      return;
    }
    if (scope.isCurrent()) await scope.close();
  },
});

function openMembership(user: User) {
  membershipReady.value = false;
  membershipError.value = '';
  assignments.setState({ title: `${membershipModal.title} · ${user.userName}` });
  assignments.open(user);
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
  await gridApi.query({ refresh: true });
}
</script>

<template>
  <Page>
    <Card title="用户管理">
      <template #extra>
        <Button type="primary" :disabled="savingRow" @click="handleEditUser()">新增用户</Button>
      </template>
      <Alert v-if="loadError" type="error" class="mb-4" :message="loadError">
        <template #action>
          <Button size="small" @click="gridApi.query()">重试读取</Button>
        </template>
      </Alert>
      <Alert v-if="actionError" type="error" class="mb-4" :message="actionError" />
      <UserGrid>
        <template #loading><span role="status">正在加载用户…</span></template>
        <template #empty>
          <span v-if="!loading && !loadError">没有匹配的用户</span>
        </template>
        <template #pageSummary="{ total, currentPage }">
          <span v-if="!loading && !loadError">共 {{ total }} 条，第 {{ currentPage }} 页</span>
        </template>
        <template #status="{ row }">
          <Tag :color="row.isActive ? 'green' : 'default'">
            {{ row.isActive ? '启用' : '停用' }}
          </Tag>
          <Tag v-if="row.isLocked" color="orange">已锁定</Tag>
        </template>
        <template #roles="{ row }">{{ row.roles.join('、') || '—' }}</template>
        <template #actions="{ row }">
          <Space>
            <Button type="link" size="small" :disabled="rowDisabled" @click="handleEditUser(row)">编辑</Button>
            <Button v-if="access.accessCodes.includes('IAM.Organizations')" type="link" size="small"
              :disabled="rowDisabled" @click="openMembership(row)">组织任职</Button>
            <Button v-if="access.accessCodes.includes('IAM.Roles')" type="link" size="small"
              :disabled="rowDisabled" @click="handleAssignRoles(row)">分配角色</Button>
            <Popconfirm :title="row.isActive ? '停用并退出所有设备？' : '重新启用此用户？'"
              @confirm="handleRowAction(() => setUserActive(row.id, { isActive: !row.isActive }))">
              <Button type="link" size="small" :disabled="rowDisabled">{{ row.isActive ? '停用' : '启用' }}</Button>
            </Popconfirm>
            <Popconfirm v-if="row.isLocked" title="解除登录锁定？"
              @confirm="handleRowAction(() => unlockUser(row.id))">
              <Button type="link" size="small" :disabled="rowDisabled">解锁</Button>
            </Popconfirm>
            <Button type="link" size="small" :disabled="rowDisabled"
              @click="handleResetPassword(row)">重置密码</Button>
            <Popconfirm :title="`强制 ${row.userName} 的所有设备下线？`"
              @confirm="handleRowAction(() => forceLogoutUser(row.id))">
              <Button type="link" size="small" danger :disabled="rowDisabled">强制下线</Button>
            </Popconfirm>
            <Popconfirm title="删除此用户并退出所有设备？" @confirm="handleRowAction(() => deleteUser(row.id), 'delete')">
              <Button type="link" size="small" danger :disabled="rowDisabled">删除</Button>
            </Popconfirm>
          </Space>
        </template>
      </UserGrid>
    </Card>
    <MembershipModal>
      <Alert v-if="membershipError" type="error" :message="membershipError" />
      <p v-if="!membershipReady && !membershipError">正在读取任职…</p>
      <div v-show="membershipReady"><MembershipForm /></div>
    </MembershipModal>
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
