<script setup lang="ts">
import type { VxeTableGridOptions } from '#/adapter/vxe-table';
import type { DelegationFields, DelegationOptions } from '#/api/delegation';
import type { Organization } from '#/api/organization';
import type { Position } from '#/api/position';
import type { RoleChoice, RoleGrant, ScopedRole } from '#/api/scoped-role';
import type { UpdateUserInput, User } from '#/api/user';
import type { ModalScope } from '#/hooks';

import { computed, nextTick, ref } from 'vue';

import { canOperate } from '#/utils/iam-operations';
import { useAccessStore } from '@vben/stores';
import { Page } from '@vben/common-ui';
import {
  Alert, Button, Card, Popconfirm, Space, Tag,
} from 'ant-design-vue';

import { loadDelegation, saveDelegation } from '#/api/delegation';
import { getMembership, getOrganizations, setMembership } from '#/api/organization';
import { getPositions, transferMember } from '#/api/position';
import { getAssignmentHistory, getRoleChoices, grantRole, revokeRole } from '#/api/scoped-role';
import { useVbenVxeGrid } from '#/adapter/vxe-table';
import {
  createUser, deleteUser, forceLogoutUser, getRoleNames, getUser, getUserList, resetUserPassword,
  setUserActive, setUserRoles, unlockUser, updateUser,
} from '#/api/user';
import { useForm, useModal } from '#/hooks';

import { delegationForm, delegationModal, localInput } from './config/delegation';
import { membershipForm, membershipModal } from './config/membership';
import { columns, profileFields } from './config/columns';
import { editUserTitle, passwordModalConfig, roleModalConfig, userModalConfig } from './config/modals';
import { passwordFormConfig } from './config/password-form';
import { getRoleFormConfig } from './config/role-form';
import { grantState, localTime, scopedRoleForm, scopedRoleModal } from './config/scoped-role';
import { searchFormConfig } from './config/search';
import { getUserFormConfig } from './config/user-form';

const access = useAccessStore();
const can = (operation: string) => canOperate(access.accessCodes, operation);

// 查询与分页
const delegated = ref(false);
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
    columns: columns([]),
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
              const { total, items } = await read;
              if (id !== requestId) return false;
              if (items.length) delegated.value = !!items[0]?.delegated;
              const lastPage = Math.ceil(total / pageSize);
              // VXE 只会修正越界页码。仅在有数据且页码严格减小时补读。
              if (lastPage > 0 && lastPage < page) {
                page = lastPage;
                await gridApi.grid.setCurrentPage(page);
                continue;
              }
              gridApi.setGridOptions({ columns: columns(items) });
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
const viewing = ref(false);
const detail = ref<User>();
const writable = computed(() => viewing.value ? [] : detail.value?.writableFields);
const displayFields = computed(() => profileFields.filter(({ field }) =>
  detail.value && Object.hasOwn(detail.value, field) &&
  (!writable.value?.includes(field) || detail.value.maskedFields?.includes(field))));
function canEdit(row: User) {
  return !row.allowedActions || (row.allowedActions.includes('IAM.User.Get') &&
    row.allowedActions.includes('IAM.User.Update') && !!row.writableFields?.length);
}
const userReady = ref(false);
const userError = ref('');
const [UserForm, userFormApi] = useForm<UpdateUserInput & { password?: string }>(
  computed(() => getUserFormConfig(editing.value, writable.value)),
);
const [UserModal, userModalApi] = useModal<User>(userModalConfig, {
  onOpened: handleUserOpened,
  onConfirm: handleUserSave,
  onBeforeClose: () => userFormApi.resetForm(),
});

function handleEditUser(user?: User, readOnly = false) {
  viewing.value = readOnly;
  detail.value = undefined;
  editing.value = !!user;
  userError.value = '';
  userReady.value = false;
  userModalApi.setState({
    title: readOnly ? '用户详情' : user ? editUserTitle : userModalConfig.title,
    showConfirmButton: !readOnly,
  });
  userModalApi.open(user);
}

async function handleUserOpened(scope: ModalScope<User>) {
  await userFormApi.resetForm();
  if (!scope.isCurrent()) return;
  const user = scope.getData();
  if (user?.allowedActions) {
    try {
      const current = await getUser(user.id);
      if (!scope.isCurrent()) return;
      if (current.id !== user.id || !current.maskedFields || !current.writableFields ||
        (!viewing.value && !current.writableFields.length)) throw new Error('无权执行该操作');
      detail.value = current;
      await nextTick();
      if (!scope.isCurrent()) return;
      await userFormApi.resetForm();
      if (!scope.isCurrent()) return;
      const initial: Partial<UpdateUserInput> = {};
      for (const { field } of profileFields) {
        if (writable.value?.includes(field) && !current.maskedFields.includes(field)) {
          initial[field] = current[field] ?? '';
        }
      }
      if (!viewing.value) await userFormApi.setValues(initial);
    } catch (e) {
      if (scope.isCurrent()) userError.value = (e as Error).message;
      throw e;
    }
  } else if (user) {
    await userFormApi.setValues({
      email: user.email ?? '', name: user.name, phoneNumber: user.phoneNumber ?? '', userName: user.userName ?? '',
    });
  }
  if (scope.isCurrent()) userReady.value = true;
}

async function handleUserSave(scope: ModalScope<User>) {
  if (viewing.value) return;
  userError.value = '';
  const values = await userFormApi.validateAndGetValues();
  if (!values || !scope.isCurrent()) return;
  const user = scope.getData();
  const { email, name, phoneNumber, userName, password } = values;
  const profile = { email, name, phoneNumber, userName };
  try {
    if (user?.allowedActions) {
      const current = detail.value;
      if (!current) return;
      const changed: Partial<UpdateUserInput> = {};
      for (const { field } of profileFields) {
        if (!current.writableFields?.includes(field)) continue;
        const previous = current.maskedFields?.includes(field) ? '' : current[field] ?? '';
        if (profile[field] !== undefined && previous !== profile[field]) changed[field] = profile[field];
      }
      if (!Object.keys(changed).length) return scope.close();
      await updateUser(user.id, changed);
    } else if (user) await updateUser(user.id, profile);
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
  passwordModalApi.setState({ title: `${passwordModalConfig.title} · ${user.userName ?? user.name ?? user.id}` });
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

// 管理委派
const delegationOptions = ref<DelegationOptions>();
const delegationError = ref('');
const delegationReady = ref(false);
let delegationVersion = 0;
const [DelegationForm, delegationFields] = useForm<DelegationFields>(
  computed(() => delegationForm(delegationOptions.value)),
);
const [DelegationModal, delegationEditor] = useModal<User>(delegationModal, {
  async onOpened(scope) {
    try {
      await delegationFields.resetForm();
      const user = scope.getData();
      if (!scope.isCurrent() || !user) return;
      const { options, value } = await loadDelegation(user.id);
      if (!scope.isCurrent()) return;
      delegationOptions.value = options;
      delegationVersion = value.version;
      await delegationFields.setValues({
        applications: value.applications, assignableRoleIds: value.assignableRoleIds,
        organizationIds: value.organizationIds, policyIds: value.policyIds,
        roleIds: value.roleIds, userIds: value.userIds,
        startsAt: localInput(value.startsAt), endsAt: localInput(value.endsAt),
      });
      if (scope.isCurrent()) delegationReady.value = true;
    } catch (error) {
      if (scope.isCurrent()) delegationError.value = (error as Error).message;
      throw error;
    }
  },
  async onConfirm(scope) {
    const fields = await delegationFields.validateAndGetValues();
    const user = scope.getData();
    if (!scope.isCurrent() || !user || !fields) return;
    try {
      await saveDelegation(user.id, delegationVersion, fields);
    } catch (error) {
      if (scope.isCurrent()) delegationError.value = (error as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await gridApi.query({ refresh: true });
  },
});

function openDelegation(user: User) {
  delegationReady.value = false;
  delegationError.value = '';
  delegationEditor.setState({ title: `管理委派 · ${user.userName ?? user.name ?? user.id}` });
  delegationEditor.open(user);
}

// 组织任职
const membershipNodes = ref<Organization[]>([]);
const membershipPositions = ref<Position[]>();
const membershipError = ref('');
const membershipReady = ref(false);
let membershipVersion = 0;
const [MembershipForm, membership] = useForm<{ positionIds?: string[]; primaryId?: string; secondaryIds?: string[] }>(
  computed(() => membershipForm(membershipNodes.value, membershipPositions.value)),
);
const [MembershipModal, assignments] = useModal<User>(membershipModal, {
  async onOpened(scope) {
    try {
      await membership.resetForm();
      const user = scope.getData();
      if (!user || !scope.isCurrent()) return;
      const [nodes, value, posts] = await Promise.all([
        getOrganizations(), getMembership(user.id),
        access.accessCodes.includes('IAM.Roles') ? getPositions() : undefined,
      ]);
      if (!scope.isCurrent()) return;
      membershipNodes.value = nodes;
      membershipPositions.value = posts?.filter(post =>
        post.enabled && nodes.some(node => node.enabled && node.id === post.organizationId));
      membershipVersion = value.version;
      await membership.setValues({
        positionIds: membershipPositions.value?.filter(post => value.positionIds.includes(post.id)).map(post => post.id),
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
    const organizationIds = primaryId ? [primaryId, ...secondary] : [];
    const positionIds = values.positionIds ?? [];
    const invalid = membershipPositions.value?.find(post =>
      positionIds.includes(post.id) && !organizationIds.includes(post.organizationId));
    if (invalid) {
      membershipError.value = `请移除「${invalid.name}」或选择该岗位所属的组织。`;
      return;
    }
    const change = { organizationIds, primaryId, version: membershipVersion };
    try {
      if (membershipPositions.value) await transferMember(user.id, change, positionIds);
      else await setMembership(user.id, change);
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
  assignments.setState({ title: `${membershipModal.title} · ${user.userName ?? user.name ?? user.id}` });
  assignments.open(user);
}

// 组织角色
const scopedNodes = ref<Organization[]>([]);
const historyNodes = ref<Organization[]>([]);
const historyEnded = ref(false);
const historyTotal = ref(0);
const historyLoading = ref(false);
let historyPage = 1;
const scopedOptions = ref<RoleChoice[]>([]);
const grants = ref<ScopedRole[]>([]);
const pendingRevocation = ref<ScopedRole>();
const scopedReady = ref(false);
const scopedError = ref('');
let grantVersion = 0;
const [ScopedRoleForm, scopedFormApi] = useForm<RoleGrant>(
  computed(() => scopedRoleForm(scopedNodes.value, scopedOptions.value)),
);
const [ScopedRoleModal, scopedModalApi] = useModal<User>(scopedRoleModal, {
  async onOpened(scope) {
    try {
      await scopedFormApi.resetForm();
      const user = scope.getData();
      if (!user || !scope.isCurrent()) return;
      const [nodes, membership, options, current] = await Promise.all([
        getOrganizations(), getMembership(user.id), getRoleChoices(user.delegated), getAssignmentHistory(user.id),
      ]);
      if (!scope.isCurrent()) return;
      scopedNodes.value = nodes.filter(node => node.enabled && membership.organizationIds.includes(node.id));
      scopedOptions.value = options;
      historyNodes.value = nodes;
      grants.value = current.items;
      historyTotal.value = current.total;
      historyEnded.value = !current.items.length;
      historyPage = 1;
      grantVersion = membership.version;
      scope.setState({ confirmDisabled: scopedNodes.value.length === 0 });
      scopedReady.value = true;
    } catch (error) {
      if (scope.isCurrent()) scopedError.value = (error as Error).message;
      throw error;
    }
  },
  async onConfirm(scope) {
    const user = scope.getData();
    if (!user) return;
    scopedError.value = '';
    try {
      const target = pendingRevocation.value;
      if (target) {
        await revokeRole(user.id, target.id);
      } else {
        const values = await scopedFormApi.validateAndGetValues();
        if (!values || !scope.isCurrent()) return;
        await grantRole(user.id, grantVersion, values);
      }
    } catch (error) {
      if (scope.isCurrent()) scopedError.value = (error as Error).message;
      return;
    }
    if (scope.isCurrent()) await scope.close();
  },
});

function openScopedRoles(user: User) {
  scopedReady.value = false;
  scopedError.value = '';
  pendingRevocation.value = undefined;
  historyLoading.value = false;
  grants.value = [];
  scopedModalApi.setState({ title: `${scopedRoleModal.title} · ${user.userName ?? user.name ?? user.id}` });
  scopedModalApi.open(user);
}

async function loadOlderGrants() {
  const user = scopedModalApi.getData();
  if (!user || historyLoading.value) return;
  const current = grants.value;
  historyLoading.value = true;
  scopedError.value = '';
  try {
    const result = await getAssignmentHistory(user.id, historyPage + 1);
    if (grants.value !== current) return;
    const previous = new Set(current.map(grant => grant.id));
    current.push(...result.items.filter(grant => !previous.has(grant.id)));
    historyPage++;
    historyTotal.value = result.total;
    historyEnded.value = !result.items.length;
  } catch (error) {
    if (grants.value === current) scopedError.value = (error as Error).message;
  } finally {
    if (grants.value === current) historyLoading.value = false;
  }
}

function describeGrant(grant: ScopedRole) {
  const role = scopedOptions.value.find(item => item.id === grant.roleId);
  const node = historyNodes.value.find(item => item.id === grant.organizationId);
  return `${node?.name ?? grant.organizationId} · ${role?.name ?? grant.roleId}`;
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
  roleModalApi.setState({ title: `${roleModalConfig.title} · ${user.userName ?? user.name ?? user.id}` });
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
    await roleFormApi.setValues({ roles: [...(user.roles ?? [])] });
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
        <Button v-if="!delegated && can('User.Create')" type="primary" :disabled="savingRow" @click="handleEditUser()">新增用户</Button>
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
          <Tag v-if="row.isActive !== undefined" :color="row.isActive ? 'green' : 'default'">
            {{ row.isActive ? '启用' : '停用' }}
          </Tag>
          <Tag v-if="row.isLocked" color="orange">已锁定</Tag>
        </template>
        <template #roles="{ row }">{{ row.roles?.join('、') || '—' }}</template>
        <template #actions="{ row }">
          <Space>
            <Button v-if="row.allowedActions?.includes('IAM.User.Get')" type="link" size="small"
              :disabled="rowDisabled" @click="handleEditUser(row, true)">详情</Button>
            <Button v-if="canEdit(row)" type="link" size="small" :disabled="rowDisabled" @click="handleEditUser(row)">编辑</Button>
            <Button v-if="access.accessCodes.includes('IAM.Organizations')" type="link" size="small"
              :disabled="rowDisabled" @click="openMembership(row)">组织任职</Button>
            <Button v-if="access.accessCodes.includes('IAM.Roles') && access.accessCodes.includes('IAM.Organizations')"
              type="link" size="small" :disabled="rowDisabled" @click="openScopedRoles(row)">组织角色</Button>
            <Button v-if="row.canDelegate && access.accessCodes.includes('IAM.Roles') && access.accessCodes.includes('IAM.Organizations')"
              type="link" size="small" :disabled="rowDisabled" @click="openDelegation(row)">管理委派</Button>
            <Button v-if="row.roles && !row.delegated && access.accessCodes.includes('IAM.Roles') &&
              can('User.AssignRoles') && can('Role.List')" type="link" size="small"
              :disabled="rowDisabled" @click="handleAssignRoles(row)">分配角色</Button>
            <Popconfirm v-if="row.isActive !== undefined && can('User.SetActive')" :title="row.isActive ? '停用并退出所有设备？' : '重新启用此用户？'"
              @confirm="handleRowAction(() => setUserActive(row.id, { isActive: !row.isActive }))">
              <Button type="link" size="small" :disabled="rowDisabled">{{ row.isActive ? '停用' : '启用' }}</Button>
            </Popconfirm>
            <Popconfirm v-if="row.isLocked && can('User.Unlock')" title="解除登录锁定？"
              @confirm="handleRowAction(() => unlockUser(row.id))">
              <Button type="link" size="small" :disabled="rowDisabled">解锁</Button>
            </Popconfirm>
            <Button v-if="can('User.ResetPassword')" type="link" size="small" :disabled="rowDisabled"
              @click="handleResetPassword(row)">重置密码</Button>
            <Popconfirm v-if="can('User.ForceLogout')" :title="`强制 ${row.userName ?? row.name ?? row.id} 的所有设备下线？`"
              @confirm="handleRowAction(() => forceLogoutUser(row.id))">
              <Button type="link" size="small" danger :disabled="rowDisabled">强制下线</Button>
            </Popconfirm>
            <Popconfirm v-if="can('User.Delete')" title="删除此用户并退出所有设备？" @confirm="handleRowAction(() => deleteUser(row.id), 'delete')">
              <Button type="link" size="small" danger :disabled="rowDisabled">删除</Button>
            </Popconfirm>
          </Space>
        </template>
      </UserGrid>
    </Card>
    <DelegationModal>
      <Alert v-if="delegationError" type="error" :message="delegationError" />
      <p v-if="!delegationReady && !delegationError">正在读取委派范围…</p>
      <div v-show="delegationReady">
        <p class="mb-3">委派只限制已有管理权限。时间均留空表示长期有效，清空所有名单可收回范围。</p>
        <DelegationForm />
      </div>
    </DelegationModal>
    <ScopedRoleModal>
      <Alert v-if="scopedError" type="error" :message="scopedError" />
      <p v-if="!scopedReady && !scopedError">正在读取组织角色…</p>
      <div v-show="scopedReady">
        <Alert v-if="pendingRevocation" type="warning"
          :message="`确认撤销「${describeGrant(pendingRevocation)} · ${pendingRevocation.reason}」？其他分配将保留。`" />
        <div v-show="!pendingRevocation">
          <h3 class="mb-2 font-medium">分配历史</h3>
          <p v-if="!grants.length">尚未分配组织角色。</p>
          <div v-else class="max-h-56 overflow-y-auto">
            <div v-for="grant in grants" :key="grant.id" class="mb-3 break-words border-b pb-2">
              <div class="flex items-center justify-between">
                <strong>{{ describeGrant(grant) }}</strong>
                <Button v-if="!grant.revokedAt && grantState(grant) !== '已到期'"
                  danger type="link" @click="pendingRevocation = grant">撤销分配</Button>
              </div>
              <Tag>{{ grant.source === 'Temporary' ? '临时代理' : '永久分配' }} · {{ grantState(grant) }}</Tag>
              {{ grant.reason }}
              <p v-if="grant.startsAt && grant.endsAt">
                {{ localTime(grant.startsAt) }} 至 {{ localTime(grant.endsAt) }}（不含）
              </p>
              <p class="text-xs">授权人 {{ grant.grantedBy }} · {{ localTime(grant.grantedAt) }}</p>
              <p v-if="grant.revokedAt" class="text-xs">
                撤销人 {{ grant.revokedBy }} · {{ localTime(grant.revokedAt) }}
              </p>
            </div>
            <Button v-if="!historyEnded && grants.length < historyTotal" :loading="historyLoading"
              type="link" @click="loadOlderGrants">加载更早记录</Button>
          </div>
          <p v-if="!scopedNodes.length">请先设置组织任职。</p>
          <div v-show="scopedNodes.length">
            <h3 class="my-3 font-medium">新增分配</h3>
            <p>默认永久有效。临时代理请设置本地起止时间。</p>
            <ScopedRoleForm />
          </div>
        </div>
      </div>
    </ScopedRoleModal>
    <MembershipModal>
      <p>移除任职会同时撤销该组织的角色分配。重新加入时需要重新授权。</p>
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
      <p>这里分配的角色在全局生效。如需限定任职范围，请使用「组织角色」。</p>
      <Alert v-if="roleError" type="error" class="mb-4" :message="roleError" />
      <Button v-if="!roleReady && roleError" @click="handleRetryRoles">重新加载角色</Button>
      <p v-else-if="!roleReady">正在加载角色…</p>
      <div v-show="roleReady"><RoleForm /></div>
    </RoleModal>
    <UserModal>
      <Alert v-if="userError" type="error" class="mb-4" :message="userError" />
      <dl v-if="userReady && detail" class="mb-4 grid grid-cols-[6rem_1fr] gap-2">
        <template v-for="{ field, title } in displayFields" :key="field">
          <dt>{{ title }}</dt>
          <dd>{{ detail[field] ?? '空值' }}</dd>
        </template>
      </dl>
      <div v-show="userReady && !viewing"><UserForm /></div>
    </UserModal>
  </Page>
</template>
