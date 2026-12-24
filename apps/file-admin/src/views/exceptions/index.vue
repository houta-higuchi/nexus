<script setup lang="ts">
import { listExceptions } from '#/api/file/archives';
import ManagementPage from '#/components/file/ManagementPage.vue';
import { useFileGrid } from '#/hooks/file-grid';
import { columns } from './config';

const { Grid, read, busy, error } = useFileGrid(columns, listExceptions);
</script>

<template>
  <ManagementPage title="归档异常" description="仅显示当前异常。修正文件标签或目录配置后，重新归档将解除异常。"
    :busy="busy" :error="error" @read="read">
    <Grid>
      <template #file="{ row }">
        <RouterLink :to="{ path: '/explorer', query: { fileId: row.fileId } }">{{ row.fileId }}</RouterLink>
      </template>
    </Grid>
  </ManagementPage>
</template>
