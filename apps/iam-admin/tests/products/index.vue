<script setup lang="ts">
import type { Product, ProductCardPage, ProductQuery } from './api';

import { computed, nextTick, ref } from 'vue';
import { Alert, Button, Space } from 'ant-design-vue';

import { useVbenVxeGrid } from '#/adapter/vxe-table';
import { useForm, useModal } from '#/hooks';

import { exportProducts, getExportOptions, getProduct, getProducts, loadForEdit } from './api';
import { columns, display, fields } from './config/columns';
import { exportForm, exportModal } from './config/export';
import { queryForm } from './config/query';

const summary = ref('');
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

let capabilities: ProductCardPage['costQueries'] = [];

function configure(queries: ProductCardPage['costQueries']) {
  if (queries.join() === capabilities.join()) return;
  capabilities = queries;
  api.formApi.setLatestSubmissionValues({});
  api.setState({ formOptions: queryForm(queries), showSearchForm: queries.length > 0 });
}

const [Grid, api] = useVbenVxeGrid<Product>({
  formOptions: queryForm([]),
  showSearchForm: false,
  gridOptions: {
    columns: columns([]),
    pagerConfig: { pageSize: 20 },
    proxyConfig: {
      ajax: {
        async query({ page }: { page: { currentPage: number; pageSize: number } }, values: ProductQuery = {}) {
          const id = ++request;
          clearSelection();
          summary.value = '';
          try {
            const result = await getProducts(page.currentPage, page.pageSize, values);
            if (id === request) {
              configure(result.costQueries ?? []);
              api.setGridOptions({ columns: columns(result.items) });
              summary.value = [
                result.costTotal == null ? '' : `合计 ${result.costTotal}`,
                result.costGroupCount == null ? '' : `分组数 ${result.costGroupCount}`,
              ].filter(Boolean).join('，');
            }
            return result;
          } catch (e) {
            if (id === request) {
              configure([]);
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

const exportError = ref('');
const available = ref<string[]>([]);
const [ExportForm, form] = useForm<{ columns: string[] }>(computed(() => exportForm(available.value)));
const [ExportModal, modal] = useModal(exportModal, {
  async onOpened(scope) {
    available.value = [];
    exportError.value = '';
    try {
      await form.resetForm();
      if (!scope.isCurrent()) return;
      const result = await getExportOptions();
      if (!scope.isCurrent()) return;
      available.value = result.fields;
      if (!result.fields.length) throw new Error('当前没有可导出字段');
      await nextTick();
      if (scope.isCurrent()) await form.setValues({ columns: [] });
    } catch (e) {
      if (scope.isCurrent()) exportError.value = (e as Error).message;
      throw e;
    }
  },
  async onConfirm(scope) {
    const values = await form.validateAndGetValues();
    if (!scope.isCurrent() || !values?.columns?.length) return;
    exportError.value = '';
    try {
      const file = await exportProducts(values.columns);
      if (!scope.isCurrent()) return;
      const link = document.createElement('a');
      link.href = URL.createObjectURL(new Blob([JSON.stringify(file)], { type: 'application/json' }));
      link.download = 'products.json';
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href), 0);
      await scope.close();
    } catch (e) {
      if (scope.isCurrent()) exportError.value = (e as Error).message;
    }
  },
});
</script>

<template>
  <main class="p-6">
    <h1 class="mb-4 text-xl font-semibold">商品</h1>
    <Button @click="api.query()">重读列表</Button>
    <Button @click="modal.open()">导出商品</Button>
    <ExportModal>
      <Alert v-if="exportError" type="error" :message="exportError" />
      <ExportForm />
    </ExportModal>
    <Alert v-if="error" type="error" :message="error" />
    <p v-if="summary">{{ summary }}</p>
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
