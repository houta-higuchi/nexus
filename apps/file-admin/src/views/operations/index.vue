<script setup lang="ts">
import { listOperations } from '#/api/file/operations';
import ManagementPage from '#/components/file/ManagementPage.vue';
import { useFileGrid } from '#/hooks/file-grid';
import { columns, search } from './config';

const { Grid, read, error, busy } = useFileGrid(columns, listOperations, search);
</script>

<template>
  <ManagementPage title="文件操作日志" description="按发生时间倒序展示文件、版本、标签和目录的变更记录。"
    :busy="busy" :error="error" @read="read">
    <Grid />
  </ManagementPage>
</template>
