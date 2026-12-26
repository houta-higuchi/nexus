<script setup lang="ts">
import type { MyScopes } from '#/api/scoped-role';

import { onMounted, ref } from 'vue';

import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Space } from 'ant-design-vue';

import { getMyScopes } from '#/api/scoped-role';

const selected = ref<string>();
const scopes = ref<MyScopes>();
const loading = ref(false);
const error = ref('');

async function load(organizationId?: string) {
  if (loading.value) return;
  error.value = '';
  loading.value = true;
  try {
    scopes.value = await getMyScopes(organizationId);
    selected.value = organizationId;
  } catch (e) {
    scopes.value = undefined;
    selected.value = undefined;
    error.value = (e as Error).message;
  } finally {
    loading.value = false;
  }
}

onMounted(() => load());
</script>

<template>
  <Page>
    <Card title="我的权限" :loading="loading">
      <template #extra><Button :disabled="loading" @click="load(selected)">刷新</Button></template>
      <Alert v-if="error" :message="error" type="error" />
      <template v-if="scopes">
        <p>选择组织只筛选本页的授权范围。实际操作仍需通过对应接口的权限检查。</p>
        <Space class="mb-4" wrap>
          <Button :type="selected ? 'default' : 'primary'" @click="load()">全部组织</Button>
          <Button v-for="(name, id) in scopes.organizations" :key="id"
            :type="selected === id ? 'primary' : 'default'" @click="load(String(id))">{{ name }}</Button>
        </Space>
        <table class="w-full text-left">
          <thead><tr><th class="py-2">权限码</th><th>授权范围</th></tr></thead>
          <tbody>
            <tr v-for="(ids, permission) in scopes.permissions" :key="permission" class="border-t">
              <td class="py-3">{{ permission }}</td>
              <td>{{ ids.map(id => id === null ? '全局' : scopes?.organizations[id] ?? id).join('、') }}</td>
            </tr>
          </tbody>
        </table>
      </template>
    </Card>
  </Page>
</template>
