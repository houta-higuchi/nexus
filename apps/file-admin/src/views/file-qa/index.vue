<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { Page } from '@vben/common-ui';
import { useAccessStore } from '@vben/stores';
import { Alert, Button, Card, Empty, Spin } from 'ant-design-vue';
import { assistantHome, launchFile, loadChoices, type Choice } from '#/api/file/file-qa';

const access = useAccessStore();
const rows = ref<Choice[]>([]);
const detail = ref<string>();
const cursor = ref<string>();
const busy = ref(false);
const error = ref('');
const requests = new Map<string, string>();

async function load(file?: string, next?: string) {
  if (busy.value) return;
  busy.value = true;
  error.value = '';
  detail.value = file;
  if (!next) rows.value = [];
  try {
    const result = await loadChoices(file, next);
    rows.value.push(...result.items);
    cursor.value = result.nextCursor ?? undefined;
  } catch {
    rows.value = [];
    cursor.value = undefined;
    error.value = '可用资料已变化或服务暂不可用，请重新加载。';
  } finally {
    busy.value = false;
  }
}

async function ask(row: Choice) {
  if (busy.value) return;
  busy.value = true;
  const key = [row.fileId, row.versionId, detail.value].join('/');
  const requestId = requests.get(key) ?? crypto.randomUUID();
  requests.set(key, requestId);
  try {
    const url = await assistantHome();
    const { launchId } = await launchFile(row, detail.value ? 'fixed' : 'current', requestId);
    url.searchParams.set('launch', launchId);
    const link = document.createElement('a');
    link.rel = 'noreferrer noopener';
    link.href = url.href;
    link.click();
  } catch {
    rows.value = [];
    cursor.value = undefined;
    error.value = '无法确认所选版本，请重新加载并选择。';
    busy.value = false;
  }
}

onMounted(() => load());
</script>

<template>
  <Page title="文件问答">
    <Card :title="detail ? '版本详情' : '当前版本'">
      <template #extra>
        <Button v-if="detail" :disabled="busy" @click="load()">返回列表</Button>
        <Button :disabled="busy" @click="load(detail)">重新加载</Button>
      </template>
      <Alert v-if="error" type="warning" :message="error" />
      <Spin :spinning="busy">
        <Empty v-if="!busy && !error && !rows.length" description="暂无可用资料" />
        <article v-for="row in rows" :key="row.fileId + row.versionId" class="choice">
          <strong>{{ row.fileName }} · V{{ row.version }}</strong>
          <Button v-if="!detail && access.accessCodes.includes('File.Qa.Versions')" :disabled="busy"
            @click="load(row.fileId)">版本详情</Button>
          <Button type="primary" :disabled="busy" @click="ask(row)">询问 AI</Button>
        </article>
        <Button v-if="cursor" :disabled="busy" @click="load(detail, cursor)">加载更多</Button>
      </Spin>
    </Card>
  </Page>
</template>

<style scoped>
.choice { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; padding-block: 16px; border-bottom: 1px solid #9993; }
.choice strong { flex: 1 1 210px; overflow-wrap: anywhere; }
</style>
