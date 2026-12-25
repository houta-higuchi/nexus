<script setup lang="ts">
import { onMounted, ref } from 'vue';

import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Input, Space, Table } from 'ant-design-vue';

import { adminApi } from '#/api/admin';

interface AuditRow {
  id: string;
  time: string;
  actor: string;
  actorId: string | null;
}

const columns = [
  { dataIndex: 'time', title: '时间' },
  { dataIndex: 'actor', title: '操作者' },
  { dataIndex: 'target', title: '对象' },
  { dataIndex: 'application', title: '应用' },
  { dataIndex: 'action', title: '事件' },
  { dataIndex: 'before', title: '组织变更前', width: 260 },
  { dataIndex: 'after', title: '组织变更后', width: 260 },
  { dataIndex: 'result', title: '结果' },
  { dataIndex: 'ip', title: 'IP' },
  { dataIndex: 'device', title: '设备' },
  { dataIndex: 'requestId', title: '关联请求 ID' },
];
const rows = ref<AuditRow[]>([]);
const page = ref(1);
const loading = ref(false);
const error = ref('');
const query = ref('');
let filter = '';

async function load(number: number, id = filter) {
  if (loading.value) return;
  loading.value = true;
  error.value = '';
  try {
    const data = await adminApi<AuditRow[]>(`audit?page=${number}&requestId=${encodeURIComponent(id)}`);
    rows.value = data.map(row => ({ ...row, time: new Date(row.time).toLocaleString() }));
    page.value = number;
    filter = id;
  } catch (e) {
    rows.value = [];
    error.value = (e as Error).message;
  } finally {
    loading.value = false;
  }
}
onMounted(() => load(1));
</script>

<template>
  <Page>
    <Card title="安全审计">
      <Space class="mb-4">
        <Input v-model:value="query" allow-clear placeholder="关联请求 ID" :maxlength="64" @press-enter="load(1, query.trim())" />
        <Button type="primary" :loading="loading" @click="load(1, query.trim())">查询</Button>
      </Space>
      <Alert v-if="error" :message="error" type="error" />
      <Table :columns="columns" :data-source="rows" :loading="loading" :pagination="false" row-key="id" :scroll="{ x: 'max-content' }" />
      <Space class="mt-4">
        <Button :disabled="loading || page === 1" @click="load(page - 1)">上一页</Button>
        第 {{ page }} 页
        <Button :disabled="loading || rows.length < 20" @click="load(page + 1)">下一页</Button>
      </Space>
    </Card>
  </Page>
</template>
