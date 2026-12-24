<script setup lang="ts">
import { listStorages } from '#/api/file/storage';
import ManagementPage from '#/components/file/ManagementPage.vue';
import { useFileGrid } from '#/hooks/file-grid';
import { columns } from './config';

const { Grid, read, error, busy } = useFileGrid(columns, listStorages);
</script>

<template>
  <ManagementPage title="存储统计" description="按实例统计已登记的物理内容。共享文件只计一次，暂存数据不计入。"
    :busy="busy" :error="error" @read="read">
    <Grid />
  </ManagementPage>
</template>
