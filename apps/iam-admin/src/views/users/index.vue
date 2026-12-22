<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue';

import { useAccessStore } from '@vben/stores';
import { Page } from '@vben/common-ui';
import {
  Alert, Button, Card, Form, FormItem, Input, Modal, Popconfirm, Select, Space, Table, Tag,
} from 'ant-design-vue';

import { adminApi, listAll } from '#/api/admin';

interface User {
  creationTime: string;
  email: null | string;
  id: string;
  isActive: boolean;
  isLocked: boolean;
  lastLoginTime: null | string;
  lastModificationTime: null | string;
  name: string;
  phoneNumber: null | string;
  roles: string[];
  userName: string;
}

const access = useAccessStore();
const resetting = ref<User>();
const assigning = ref<User>();
const roleOptions = ref<string[]>([]);
const selected = ref<string[]>([]);

async function chooseRoles(user: User) {
  error.value = '';
  try {
    roleOptions.value = (await listAll<{ name: string }>('roles')).map(r => r.name);
    selected.value = [...user.roles];
    assigning.value = user;
  } catch (e) {
    error.value = (e as Error).message;
  }
}

const rows = ref<User[]>([]);
const page = ref(1);
const total = ref(0);
const pageSize = 20;
const search = ref('');
const filter = ref('');
const loading = ref(false);
const saving = ref(false);
const error = ref('');
const open = ref(false);
const editing = ref('');
const draft = reactive({ email: '', name: '', password: '', phoneNumber: '', userName: '' });
let requestId = 0;

const columns = [
  { dataIndex: 'userName', title: '用户名' },
  { dataIndex: 'name', title: '姓名' },
  { key: 'status', title: '状态' },
  { key: 'roles', title: '角色' },
  { dataIndex: 'creationTime', title: '创建时间' },
  { dataIndex: 'lastModificationTime', title: '修改时间' },
  { dataIndex: 'lastLoginTime', title: '最后登录时间' },
  { key: 'actions', title: '操作', width: 560 },
];

async function load(number = 1) {
  const id = ++requestId;
  loading.value = true;
  error.value = '';
  try {
    const query = new URLSearchParams({
      page: String(number), pageSize: String(pageSize), userName: filter.value,
    });
    const result = await adminApi<{ items: User[]; total: number }>(`users?${query}`);
    if (id !== requestId) return;
    rows.value = result.items;
    page.value = number;
    total.value = result.total;
  } catch (e) {
    if (id !== requestId) return;
    rows.value = [];
    total.value = 0;
    error.value = (e as Error).message;
  } finally {
    if (id === requestId) loading.value = false;
  }
}

function edit(user?: User) {
  editing.value = user?.id ?? '';
  Object.assign(draft, {
    email: user?.email ?? '', name: user?.name ?? '', password: '',
    phoneNumber: user?.phoneNumber ?? '', userName: user?.userName ?? '',
  });
  error.value = '';
  open.value = true;
}

function close() {
  draft.password = '';
  resetting.value = undefined;
  assigning.value = undefined;
  open.value = false;
  error.value = '';
}

async function mutate(path: string, method: string, data?: unknown) {
  if (saving.value) return;
  saving.value = true;
  try {
    await adminApi(path, method, data);
    close();
    if (path === 'users') filter.value = search.value = '';
    const next = method === 'DELETE' && rows.value.length === 1 ? page.value - 1 : page.value;
    await load(path === 'users' ? 1 : Math.max(1, next));
  } catch (e) {
    error.value = (e as Error).message;
  } finally {
    saving.value = false;
  }
}

function save() {
  const { password, ...profile } = draft;
  if (!profile.userName.trim() || !profile.name.trim() ||
      (!editing.value && (!password.trim() || password.length < 15))) {
    error.value = '请输入用户名、姓名及创建时所需的 15 至 128 位密码';
    return;
  }
  return editing.value
    ? mutate(`users/${editing.value}`, 'PUT', profile)
    : mutate('users', 'POST', draft);
}

onMounted(() => load());
</script>

<template>
  <Page>
    <Card title="用户管理">
      <template #extra>
        <Button type="primary" :disabled="saving" @click="edit()">新增用户</Button>
      </template>
      <Input.Search v-model:value="search" class="mb-4 max-w-sm" placeholder="按用户名搜索"
        allow-clear enter-button="搜索" @search="filter = search.trim(); load()" />
      <Alert v-if="error && !open && !assigning && !resetting" type="error" class="mb-4" :message="error" />
      <Table row-key="id" :loading="loading" :data-source="rows" :columns="columns"
        :scroll="{ x: 1120 }" :pagination="{ current: page, pageSize, total, showSizeChanger: false }"
        @change="(p) => load(p.current)">
        <template #bodyCell="{ column, record, text }">
          <template v-if="column.key === 'status'">
            <Tag :color="record.isActive ? 'green' : 'default'">
              {{ record.isActive ? '启用' : '停用' }}
            </Tag>
            <Tag v-if="record.isLocked" color="orange">已锁定</Tag>
          </template>
          <template v-else-if="column.key === 'roles'">{{ record.roles.join('、') || '—' }}</template>
          <Space v-else-if="column.key === 'actions'">
            <Button type="link" size="small" :disabled="saving" @click="edit(record as User)">编辑</Button>
            <Button v-if="access.accessCodes.includes('IAM.Roles')" type="link" size="small"
              :disabled="saving" @click="chooseRoles(record as User)">分配角色</Button>
            <Popconfirm :title="record.isActive ? '停用并退出所有设备？' : '重新启用此用户？'"
              @confirm="mutate(`users/${record.id}/active`, 'PUT', { isActive: !record.isActive })">
              <Button type="link" size="small" :disabled="saving">{{ record.isActive ? '停用' : '启用' }}</Button>
            </Popconfirm>
            <Popconfirm v-if="record.isLocked" title="解除登录锁定？"
              @confirm="mutate(`users/${record.id}/unlock`, 'PUT', {})">
              <Button type="link" size="small" :disabled="saving">解锁</Button>
            </Popconfirm>
            <Button type="link" size="small" :disabled="saving"
              @click="error = ''; resetting = record as User">重置密码</Button>
            <Popconfirm :title="`强制 ${record.userName} 的所有设备下线？`"
              @confirm="mutate(`users/${record.id}/force-logout`, 'POST')">
              <Button type="link" size="small" danger :disabled="saving">强制下线</Button>
            </Popconfirm>
            <Popconfirm title="删除此用户并退出所有设备？" @confirm="mutate(`users/${record.id}`, 'DELETE')">
              <Button type="link" size="small" danger :disabled="saving">删除</Button>
            </Popconfirm>
          </Space>
          <template v-else-if="String(column.dataIndex).endsWith('Time')">
            {{ text ? new Date(text).toLocaleString() : '—' }}
          </template>
        </template>
      </Table>
    </Card>
    <Modal v-if="resetting" open :title="`重置密码 · ${resetting.userName}`" ok-text="重置"
      :confirm-loading="saving" @cancel="close"
      @ok="mutate(`users/${resetting.id}/password`, 'PUT', { password: draft.password })">
      <Alert v-if="error" type="error" :message="error" />
      <p>所有设备将退出登录，用户下次登录时必须更换密码。已锁定的账号需另行解锁。</p>
      <Input.Password v-model:value="draft.password" :maxlength="128" autocomplete="new-password"
        placeholder="临时密码，15 至 128 位" />
    </Modal>
    <Modal v-if="assigning" open :title="`分配角色 · ${assigning.userName}`" ok-text="保存"
      :confirm-loading="saving" @cancel="close"
      @ok="mutate(`users/${assigning.id}/roles`, 'PUT', { roles: selected })">
      <Alert v-if="error" type="error" :message="error" />
      <Select v-model:value="selected" mode="multiple" class="w-full" placeholder="无角色"
        :options="roleOptions.map(value => ({ value }))" />
    </Modal>
    <Modal :open="open" :title="editing ? '编辑用户' : '新增用户'" ok-text="保存"
      :confirm-loading="saving" @ok="save" @cancel="close">
      <Alert v-if="error" class="mb-4" type="error" :message="error" />
      <Form layout="vertical" :model="draft" @finish="save">
        <FormItem label="用户名" name="userName" required>
          <Input v-model:value="draft.userName" :maxlength="256" />
        </FormItem>
        <FormItem label="姓名" name="name" required>
          <Input v-model:value="draft.name" :maxlength="64" />
        </FormItem>
        <FormItem v-if="!editing" label="初始密码" name="password" required>
          <Input.Password v-model:value="draft.password" :maxlength="128" autocomplete="new-password" placeholder="15 至 128 位" />
        </FormItem>
        <FormItem label="邮箱" name="email"><Input v-model:value="draft.email" :maxlength="256" /></FormItem>
        <FormItem label="手机号" name="phoneNumber"><Input v-model:value="draft.phoneNumber" :maxlength="16" /></FormItem>
      </Form>
    </Modal>
  </Page>
</template>
