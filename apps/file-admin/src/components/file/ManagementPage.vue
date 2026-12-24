<script setup lang="ts">
import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Space } from 'ant-design-vue';
import { RefreshCw } from 'lucide-vue-next';

defineProps<{ title: string; description: string; error: string; busy: boolean }>();
defineEmits<{ read: [] }>();
</script>

<template>
  <Page>
    <Card class="management">
      <header class="mb-5 flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 class="mb-1 text-lg font-semibold">{{ title }}</h1>
          <p class="text-muted-foreground m-0 text-sm">{{ description }}</p>
        </div>
        <Space>
          <Button aria-label="刷新" :disabled="busy" @click="$emit('read')"><RefreshCw :size="15" /></Button>
          <slot name="actions" />
        </Space>
      </header>
      <Alert v-if="error" class="mb-3" type="error" show-icon :message="error">
        <template #action><Button size="small" @click="$emit('read')">重试读取</Button></template>
      </Alert>
      <div v-show="!error"><slot /></div>
    </Card>
  </Page>
</template>

<style scoped>
.management :deep(.vxe-body--row) { height: 54px; }
.management :deep(.ant-btn-link) { padding-inline: 5px; }
</style>
