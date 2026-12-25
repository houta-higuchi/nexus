<script setup lang="ts">
import type { RecycledFile } from '#/api/file';

import { computed } from 'vue';
import { Page } from '@vben/common-ui';
import { Button, Card, Popconfirm, message } from 'ant-design-vue';
import { useFileGrid } from '#/hooks/file-grid';
import { getRecycled, purgeFile, restoreFile } from '#/api/file';
import FileBatch from '../explorer/components/FileBatch.vue';
import { columns } from './config/columns';

const { Grid: RecycleGrid, read, error, busy, act, currentPage } = useFileGrid<RecycledFile>(
  columns, ({ page, pageSize }) => getRecycled(page, pageSize), undefined, 'id', 'total',
);
const pageIds = computed(() => currentPage.value?.items.map(item => item.id) ?? []);
const count = computed(() => currentPage.value?.total ?? 0);

function change(item: RecycledFile, permanent = false) {
  return act(async () => {
    if (permanent) await purgeFile(item.id);
    else await restoreFile(item.id);
    message.success(permanent ? '已永久删除' : '已恢复文件');
  });
}
</script>

<template>
  <Page>
    <Card title="回收站">
      <template #extra><RouterLink to="/explorer">返回文件资源管理器</RouterLink></template>
      <p class="mb-4">恢复后保留历史版本，重新关联可用的原目录并触发归档。永久删除后无法恢复。</p>
      <div v-if="error" role="alert">{{ error }}<Button type="link" @click="read()">重试读取</Button></div>
      <FileBatch class="mb-4 text-primary" :recycled-ids="pageIds" :total="count"
        :disabled="busy || !!error" @finished="read()" />
      <RecycleGrid>
        <template #empty><span v-if="!busy && !error">回收站为空</span></template>
        <template #total="{ total }"><span v-if="!busy && !error">共 {{ total }} 项</span></template>
        <template #actions="{ row }">
          <Button type="link" :disabled="busy" @click="change(row)">恢复文件</Button>
          <Popconfirm :title="'永久删除「' + row.name + '」及所有版本？'" ok-text="永久删除" cancel-text="取消" @confirm="change(row, true)">
            <Button type="link" danger :disabled="busy">永久删除</Button>
          </Popconfirm>
        </template>
      </RecycleGrid>
    </Card>
  </Page>
</template>
