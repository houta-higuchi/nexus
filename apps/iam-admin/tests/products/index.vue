<script setup lang="ts">
import type { Product } from './api';

import { ref } from 'vue';
import { Alert, Button, Space } from 'ant-design-vue';

import { useVbenVxeGrid } from '#/adapter/vxe-table';

import { getProduct, getProducts, loadForEdit } from './api';
import { columns, display, fields } from './config/columns';

const error = ref('');
const detail = ref<Product>();
const editing = ref('');
let selection = 0;
let request = 0;

function clearSelection() {
  error.value = '';
  detail.value = undefined;
  editing.value = '';
  return ++selection;
}

const [Grid, api] = useVbenVxeGrid<Product>({
  gridOptions: {
    columns: columns([]),
    pagerConfig: { pageSize: 20 },
    proxyConfig: {
      ajax: {
        async query({ page }: { page: { currentPage: number; pageSize: number } }) {
          const id = ++request;
          clearSelection();
          try {
            const result = await getProducts(page.currentPage, page.pageSize);
            if (id === request) api.setGridOptions({ columns: columns(result.items) });
            return result;
          } catch (e) {
            if (id === request) {
              error.value = (e as Error).message;
              api.setGridOptions({ columns: columns([]) });
            }
            return { items: [], total: 0 };
          }
        },
      },
    },
  },
});

async function select(name: string, edit: boolean) {
  const id = clearSelection();
  try {
    if (edit) {
      const value = await loadForEdit(name);
      if (id === selection) editing.value = value;
    } else {
      const value = await getProduct(name);
      if (id === selection) detail.value = value;
    }
  } catch (e) {
    if (id === selection) error.value = (e as Error).message;
  }
}
</script>

<template>
  <main class="p-6">
    <h1 class="mb-4 text-xl font-semibold">商品</h1>
    <Button @click="api.query()">重读列表</Button>
    <Alert v-if="error" type="error" :message="error" />
    <Grid>
      <template #actions="{ row }">
        <Space>
          <Button v-if="row.allowedActions.includes('IAM.Product.Card')" type="link"
            @click="select(row.name, false)">详情</Button>
          <Button v-if="row.allowedActions.includes('IAM.Product.Edit')" type="link"
            @click="select(row.name, true)">编辑</Button>
        </Space>
      </template>
    </Grid>
    <section v-if="detail" aria-label="商品详情">
      <h2>商品详情</h2>
      <dl>
        <template v-for="{ field, title } in fields" :key="field">
          <template v-if="Object.hasOwn(detail, field)">
            <dt>{{ title }}</dt>
            <dd>{{ display(detail[field]) }}</dd>
          </template>
        </template>
      </dl>
    </section>
    <p v-if="editing">已加载可编辑商品 {{ editing }}</p>
  </main>
</template>
