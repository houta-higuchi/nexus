<script setup lang="ts">
import type { AuditFilter, AuditRow } from '#/api/audit';

import { onMounted, ref } from 'vue';

import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Space, Table } from 'ant-design-vue';

import { getAudit } from '#/api/audit';
import { useForm } from '#/hooks';

import { columns, reasons, search } from './config/audit';

function hop(row: AuditRow): Record<string, string> | undefined {
  if (row.action !== 'DelegatedCallAllowed' && row.action !== 'DelegatedCallDenied') return;
  try {
    return JSON.parse(row.after || '{}');
  } catch {
    return {};
  }
}

const rows = ref<(AuditRow & { hop?: Record<string, string> })[]>([]);
const page = ref(1);
const loading = ref(false);
const error = ref('');
let filter: AuditFilter = 'requestId';
let value = '';
let request = 0;

async function load(number: number, key = filter, id = value) {
  const current = ++request;
  loading.value = true;
  error.value = '';
  rows.value = [];
  try {
    const data = await getAudit(number, key, id);
    if (current !== request) return;
    rows.value = data.map(row => ({ ...row, hop: hop(row), time: new Date(row.time).toLocaleString() }));
    page.value = number;
    filter = key;
    value = id;
  } catch (e) {
    if (current === request) error.value = (e as Error).message;
  } finally {
    if (current === request) loading.value = false;
  }
}

const [SearchForm, form] = useForm<{ id: string }>(search, {
  onSubmit: values => load(1, 'requestId', values.id?.trim() || ''),
});

async function query(key: AuditFilter) {
  const id = (await form.getValues()).id?.trim() || '';
  if (key !== 'requestId' && !id) {
    error.value = '请填写委派链检索标识';
    return;
  }
  await load(1, key, id);
}

onMounted(() => load(1));
</script>

<template>
  <Page>
    <Card title="安全审计">
      <Space class="mb-4" wrap>
        <SearchForm />
        <Button type="primary" :loading="loading" @click="query('requestId')">查询</Button>
        <Button @click="query('chainRequestId')">按关联请求查委派链</Button>
        <Button @click="query('decisionId')">按决策标识查委派链</Button>
      </Space>
      <Alert v-if="error" :message="error" type="error" />
      <Table :columns="columns" :data-source="rows" :loading="loading" :pagination="false" row-key="id" :scroll="{ x: 'max-content' }">
        <template #bodyCell="{ column, record }">
          <div v-if="column.dataIndex === 'after' && record.hop" class="max-w-96 break-all">
            <div>{{ record.hop.source }} / {{ record.hop.sourceOperation }} ({{ record.hop.sourceRevision }})
              → {{ record.hop.application }} / {{ record.hop.operation }} ({{ record.hop.revision }})</div>
            <div v-if="record.hop.executor">执行器 {{ record.hop.executor }}</div>
            <div v-if="record.hop.clientId">直接调用方 {{ record.hop.clientId }} {{ record.hop.machine }}</div>
            <div v-if="record.action === 'DelegatedCallDenied'" class="text-destructive">
              拒绝原因 {{ reasons[record.hop.result] || record.hop.result }}
            </div>
            <div>委派链 {{ record.hop.chainId }}</div>
            <div>决策标识 {{ record.hop.decisionId }}</div>
            <div v-if="record.hop.authorizationVersion">授权版本 {{ record.hop.authorizationVersion }}</div>
          </div>
        </template>
      </Table>
      <Space class="mt-4">
        <Button :disabled="loading || page === 1" @click="load(page - 1)">上一页</Button>
        第 {{ page }} 页
        <Button :disabled="loading || rows.length < 20" @click="load(page + 1)">下一页</Button>
      </Space>
    </Card>
  </Page>
</template>
