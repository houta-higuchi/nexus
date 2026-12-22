<script setup lang="ts">
import { onMounted, ref } from 'vue';

import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Table } from 'ant-design-vue';

import { adminApi } from '#/api/admin';

interface Session {
  createdAt: string;
  device: string;
  id: string;
  lastActivityAt: string;
  userName: string;
}

const rows = ref<Session[]>([]);
const total = ref(0);
const page = ref(1);
const busy = ref(false);
const error = ref('');
const columns = [
  { dataIndex: 'userName', title: '用户名' },
  { dataIndex: 'device', title: '设备' },
  { dataIndex: 'createdAt', title: '登录时间' },
  { dataIndex: 'lastActivityAt', title: '最近活动' },
];

async function load(number = 1) {
  if (busy.value) return;
  busy.value = true;
  error.value = '';
  try {
    const data = await adminApi<{ items: Session[]; total: number }>(`sessions?page=${number}`);
    rows.value = data.items;
    total.value = data.total;
    page.value = number;
  } catch (e) {
    rows.value = [];
    total.value = 0;
    error.value = (e as Error).message;
  } finally {
    busy.value = false;
  }
}
onMounted(() => load());
</script>

<template>
  <Page>
    <Card title="在线会话">
      <template #extra><Button :loading="busy" @click="load()">刷新</Button></template>
      <Alert v-if="error" type="error" :message="error" />
      <Table row-key="id" :loading="busy" :data-source="rows" :columns="columns"
        :pagination="{ current: page, pageSize: 20, total, showSizeChanger: false }"
        @change="p => load(p.current)">
        <template #bodyCell="{ column, text }">
          <template v-if="String(column.dataIndex).endsWith('At')">
            {{ new Date(text).toLocaleString() }}
          </template>
        </template>
      </Table>
    </Card>
  </Page>
</template>
