<script setup lang="ts">
import { onMounted, ref } from 'vue';

import { Page } from '@vben/common-ui';
import { Alert, Button, Card, CheckboxGroup, Input, Modal, Popconfirm, Table, Tag } from 'ant-design-vue';

import { adminApi, listAll } from '#/api/admin';

interface Role {
  id: string;
  name: string;
  permissions: string[];
}

const rows = ref<Role[]>([]);
const options = ref<string[]>([]);
const error = ref('');
const saving = ref(false);
const open = ref(false);
const id = ref('');
const name = ref('');
const access = ref<string[]>([]);
const functions = ref<string[]>([]);
const columns = [
  { dataIndex: 'name', title: '角色名称' },
  { key: 'permissions', title: '已授权限' },
  { key: 'actions', title: '操作' },
];

async function load() {
  try {
    [rows.value, options.value] = await Promise.all([
      listAll<Role>('roles'), listAll<string>('roles/permissions'),
    ]);
  } catch (e) {
    rows.value = [];
    options.value = [];
    error.value = (e as Error).message;
  }
}

function edit(role?: Role) {
  id.value = role?.id ?? '';
  name.value = role?.name ?? '';
  access.value = role?.permissions.filter(code => code.endsWith('.Access')) ?? [];
  functions.value = role?.permissions.filter(code => !code.endsWith('.Access')) ?? [];
  error.value = '';
  open.value = true;
}

async function save(remove?: string) {
  if (saving.value) return;
  saving.value = true;
  error.value = '';
  try {
    if (remove) await adminApi(`roles/${remove}`, 'DELETE');
    else if (id.value) await adminApi(`roles/${id.value}`, 'PUT', { permissions: [...access.value, ...functions.value] });
    else await adminApi('roles', 'POST', { name: name.value, permissions: [...access.value, ...functions.value] });
    open.value = false;
    await load();
  } catch (e) {
    error.value = (e as Error).message;
  } finally {
    saving.value = false;
  }
}

onMounted(load);
</script>

<template>
  <Page>
    <Card title="角色管理">
      <template #extra>
        <Button type="primary" :disabled="!options.length || saving" @click="edit()">新增角色</Button>
      </template>
      <Alert v-if="error && !open" type="error" :message="error" />
      <Table row-key="id" :columns="columns" :data-source="rows">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'permissions'">
            <Tag v-for="code in record.permissions" :key="code">{{ code }}</Tag>
          </template>
          <template v-if="column.key === 'actions' && record.name !== '系统管理员'">
            <Button type="link" @click="edit(record as Role)">授权</Button>
            <Popconfirm title="删除角色并撤销所有成员的对应授权？" @confirm="save(record.id)">
              <Button type="link" danger>删除</Button>
            </Popconfirm>
          </template>
        </template>
      </Table>
    </Card>
    <Modal v-model:open="open" :title="id ? '编辑授权' : '新增角色'" ok-text="保存"
      :confirm-loading="saving" @ok="save()">
      <Alert v-if="error" type="error" :message="error" />
      <Input v-model:value="name" placeholder="角色名称" :disabled="!!id" :maxlength="64" />
      <h4 class="mt-4">应用访问权</h4>
      <CheckboxGroup v-model:value="access" :options="options.filter(code => code.endsWith('.Access'))" />
      <h4 class="mt-4">功能权限（需另有应用访问权）</h4>
      <CheckboxGroup v-model:value="functions" :options="options.filter(code => !code.endsWith('.Access'))" />
    </Modal>
  </Page>
</template>
