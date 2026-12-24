<script setup lang="ts">
import type { VxeTableGridOptions } from '#/adapter/vxe-table';
import type { RecycledFile } from '#/api/file';

import { ref } from 'vue';
import { Page } from '@vben/common-ui';
import { Button, Card, Popconfirm, message } from 'ant-design-vue';
import { useVbenVxeGrid } from '#/adapter/vxe-table';
import { getRecycled, purgeFile, restoreFile } from '#/api/file';
import FileBatch from '../explorer/components/FileBatch.vue';
import { columns } from './config/columns';

const saving = ref(false);
const pageIds = ref<string[]>([]);
const count = ref(0);
const error = ref('');
let generation = 0;
const reads = new WeakMap<object, ReturnType<typeof getRecycled>>();
const [RecycleGrid, gridApi] = useVbenVxeGrid<RecycledFile>({
  gridOptions: {
    columns,
    rowConfig: { keyField: 'id' },
    pagerConfig: {
      pageSize: 20, layouts: ['Total', 'PrevPage', 'Number', 'NextPage'], slots: { total: 'total' },
    },
    proxyConfig: {
      ajax: {
        async beforeQuery(params) {
          const current = ++generation;
          error.value = '';
          gridApi.setLoading(true);
          try {
            let page = params.page.currentPage;
            while (current === generation) {
              const read = getRecycled(page);
              const { total, items } = await read;
              if (current !== generation) return false;
              const last = Math.max(1, Math.ceil(total / 20));
              if (page > last) {
                page = last;
                await gridApi.grid.setCurrentPage(page);
                continue;
              }
              pageIds.value = items.map(i => i.id);
              count.value = total;
              reads.set(params, read);
              return true;
            }
            return false;
          } catch {
            if (current === generation) {
              gridApi.grid.loadData([]);
              error.value = '回收站读取失败';
            }
            return false;
          } finally {
            if (current === generation) gridApi.setLoading(false);
          }
        },
        query: params => reads.get(params)!,
      },
    },
  } satisfies VxeTableGridOptions<RecycledFile>,
});
const loading = gridApi.useStore(state => state.gridOptions?.loading);

async function change(item: RecycledFile, permanent = false) {
  if (saving.value || loading.value) return;
  saving.value = true;
  try {
    if (permanent) await purgeFile(item.id);
    else await restoreFile(item.id);
    message.success(permanent ? '已永久删除' : '已恢复文件');
    await gridApi.query();
  } catch (e) {
    message.error((e as Error).message);
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <Page>
    <Card title="回收站">
      <template #extra><RouterLink to="/explorer">返回文件资源管理器</RouterLink></template>
      <p class="mb-4">恢复后保留历史版本，重新关联可用的原目录并触发归档。永久删除后无法恢复。</p>
      <div v-if="error" role="alert">{{ error }}<Button type="link" @click="gridApi.query()">重试读取</Button></div>
      <FileBatch class="mb-4 text-primary" :recycled-ids="pageIds" :total="count"
        :disabled="!!loading || saving || !!error" @finished="gridApi.query()" />
      <RecycleGrid>
        <template #empty><span v-if="!loading && !error">回收站为空</span></template>
        <template #total="{ total }"><span v-if="!loading && !error">共 {{ total }} 项</span></template>
        <template #actions="{ row }">
          <Button type="link" :disabled="loading || saving" @click="change(row)">恢复文件</Button>
          <Popconfirm :title="'永久删除「' + row.name + '」及所有版本？'" ok-text="永久删除" cancel-text="取消" @confirm="change(row, true)">
            <Button type="link" danger :disabled="loading || saving">永久删除</Button>
          </Popconfirm>
        </template>
      </RecycleGrid>
    </Card>
  </Page>
</template>
