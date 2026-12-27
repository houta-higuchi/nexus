<script setup lang="ts">
import { computed, onActivated, onMounted, ref } from 'vue';
import { Page } from '@vben/common-ui';
import { useAccessStore } from '@vben/stores';
import { Alert, Button, Card, Empty, Spin } from 'ant-design-vue';
import { assistantHome, launchFiles, loadChoices, type Choice, type SelectedChoice } from '#/api/file/file-qa';

import { useForm } from '#/hooks';
import { search } from './config/search';

const access = useAccessStore();
const current = computed(() => access.accessCodes.includes('File.Qa.Current'));
const versions = computed(() => access.accessCodes.includes('File.Qa.Versions'));
const [VersionSearch] = useForm<{ fileId: string }>(search, {
  onSubmit: ({ fileId }) => load(fileId),
});
const rows = ref<Choice[]>([]);
const detail = ref<string>();
const cursor = ref<string>();
const busy = ref(false);
const error = ref('');
const selected = ref<SelectedChoice[]>([]);
const limit = 10;
const requests = new Map<string, string>();

function selectedIndex(row: Choice) {
  return selected.value.findIndex(item => item.fileId === row.fileId && item.versionId === row.versionId);
}

function pick(row: Choice): SelectedChoice {
  return { ...row, selection: detail.value ? 'fixed' : 'current' };
}

function toggle(row: Choice) {
  if (busy.value) return;
  const index = selectedIndex(row);
  if (index >= 0) selected.value.splice(index, 1);
  else if (selected.value.length < limit) selected.value.push(pick(row));
}

async function load(file?: string, next?: string) {
  if (busy.value || !(file ? versions.value : current.value)) return;
  busy.value = true;
  error.value = '';
  detail.value = file;
  if (!next) rows.value = [];
  try {
    const result = await loadChoices(file, next);
    rows.value.push(...result.items);
    cursor.value = result.nextCursor ?? undefined;
  } catch {
    selected.value = [];
    rows.value = [];
    cursor.value = undefined;
    error.value = '可用资料已变化或服务暂不可用，请重新加载。';
  } finally {
    busy.value = false;
  }
}

async function ask(items: SelectedChoice[]) {
  if (busy.value || !items.length || items.length > limit) return;
  busy.value = true;
  const key = JSON.stringify(items.map(({ fileId, versionId, selection }) => [fileId, versionId, selection]));
  const requestId = requests.get(key) ?? crypto.randomUUID();
  requests.set(key, requestId);
  try {
    const url = await assistantHome();
    const { launchId } = await launchFiles(items, requestId);
    url.searchParams.set('launch', launchId);
    const link = document.createElement('a');
    link.rel = 'noreferrer noopener';
    link.href = url.href;
    link.click();
  } catch {
    selected.value = [];
    rows.value = [];
    cursor.value = undefined;
    error.value = '无法确认所选版本，请重新加载并选择。';
    busy.value = false;
  }
}

function openLinkedFile() {
  const file = history.state?.qaFile;
  if (!versions.value || typeof file !== 'string' || !file) return false;
  history.replaceState({ ...history.state, qaFile: null }, '');
  void load(file);
  return true;
}

onMounted(() => {
  if (!openLinkedFile() && current.value) void load();
});
onActivated(openLinkedFile);
</script>

<template>
  <Page title="文件问答">
    <section v-if="selected.length" aria-label="已选资料" class="chosen">
      <strong>已选资料（{{ selected.length }} / {{ limit }}）</strong>
      <ol>
        <li v-for="row in selected" :key="row.fileId + row.versionId">
          <strong>{{ row.fileName }} · V{{ row.version }}</strong>
          <Button size="small" type="link" :disabled="busy" @click="toggle(row)">移除</Button>
        </li>
      </ol>
      <Button type="primary" :disabled="busy" @click="ask(selected)">询问 AI</Button>
    </section>
    <Card v-if="versions" title="按文件 ID 查看获准版本">
      <VersionSearch />
    </Card>
    <Card v-if="current || detail" :title="detail ? '版本详情' : '当前版本'">
      <template #extra>
        <Button v-if="current && detail" :disabled="busy" @click="load()">返回列表</Button>
        <Button :disabled="busy" @click="load(detail)">重新加载</Button>
      </template>
      <Alert v-if="error" type="warning" :message="error" />
      <Spin :spinning="busy">
        <Empty v-if="!busy && !error && !rows.length" description="暂无可用资料" />
        <article v-for="row in rows" :key="row.fileId + row.versionId" class="choice">
          <strong>{{ row.fileName }} · V{{ row.version }}</strong>
          <Button v-if="!detail && versions" :disabled="busy"
            @click="load(row.fileId)">版本详情</Button>
          <Button :disabled="busy || (selected.length >= limit && selectedIndex(row) < 0)" @click="toggle(row)">
            {{ selectedIndex(row) >= 0 ? '取消选择' : '加入选择' }}
          </Button>
          <Button v-if="!selected.length" type="primary" :disabled="busy" @click="ask([pick(row)])">询问 AI</Button>
        </article>
        <Button v-if="cursor" :disabled="busy" @click="load(detail, cursor)">加载更多</Button>
      </Spin>
    </Card>
  </Page>
</template>

<style scoped>
.chosen { padding: 16px; margin-bottom: 16px; background: var(--ant-color-bg-container, #8881); border-radius: 8px; }
.chosen ol { list-style: decimal; padding-inline-start: 24px; margin-block: 8px; overflow-wrap: anywhere; }
.choice { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; padding-block: 16px; border-bottom: 1px solid #9993; }
.choice strong { flex: 1 1 210px; overflow-wrap: anywhere; }
</style>
