<script setup lang="ts">
import { computed, ref } from 'vue';
import { HttpError, manageConversation, request } from './api';

type Entry = {
  conversationId: string; title: string; pinned: boolean; archived: boolean;
  updatedAt: number; snippet?: string; branch?: string;
};
const props = defineProps<{ current: string; fileChat?: boolean }>();
const emit = defineEmits<{ removed: [] }>();
const dialog = ref<HTMLDialogElement>();
const entries = ref<Entry[]>([]);
const query = ref('');
const archived = ref(false);
const editing = ref('');
const title = ref('');
const removing = ref('');
const loading = ref(false);
const saving = ref(false);
const error = ref('');
let revision = 0;
const groups = computed(() => {
  const start = new Date().setHours(0, 0, 0, 0);
  const result = new Map<string, Entry[]>();
  for (const item of entries.value) {
    const label = item.pinned ? '已置顶' : item.updatedAt >= start ? '今天'
      : new Date(item.updatedAt).toLocaleDateString('zh-CN');
    if (!result.has(label)) result.set(label, []);
    result.get(label)!.push(item);
  }
  return result;
});

function link(item: Entry) {
  const params = new URLSearchParams({ [props.fileChat ? 'fileConversation' : 'conversation']: item.conversationId });
  if (item.branch) params.set('branch', item.branch);
  return '?' + params;
}

async function load() {
  const ticket = ++revision;
  editing.value = removing.value = error.value = '';
  entries.value = [];
  loading.value = true;
  const params = new URLSearchParams({ q: query.value });
  if (!props.fileChat) params.set('archived', String(archived.value));
  try {
    const path = props.fileChat ? '/api/ai/file-qa/conversations?' : '/api/ai/conversations?';
    const rows = await request<Entry[]>(path + params);
    if (revision === ticket) entries.value = rows;
  } catch {
    if (revision === ticket) error.value = '无法读取会话，请稍后重试。';
  } finally {
    if (revision === ticket) loading.value = false;
  }
}

function open() {
  archived.value = false;
  query.value = '';
  dialog.value?.showModal();
  void load();
}

async function update(id: string, patch?: Partial<Pick<Entry, 'title' | 'pinned' | 'archived'>>) {
  if (saving.value) return;
  saving.value = true;
  try {
    await manageConversation(id, patch);
    if (!patch && props.current === id) {
      emit('removed');
      dialog.value?.close();
    } else await load();
  } catch (reason) {
    entries.value = [];
    error.value = reason instanceof HttpError && reason.status === 409
      ? '会话正在更新或执行中，请先停止任务或稍后再试。' : '未能更新会话，请刷新后重试。';
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <button class="history" :disabled="saving" @click="open">历史会话</button>
  <dialog ref="dialog" aria-label="历史会话" @close="entries = []; query = ''; revision++">
    <div class="heading"><strong>历史会话</strong><button @click="dialog?.close()">关闭</button></div>
    <input v-model="query" autofocus aria-label="搜索会话" type="search" placeholder="搜索标题、问题或回答"
      maxlength="128" :disabled="saving" @input="load">
    <div v-if="!fileChat" class="tabs">
      <button :aria-pressed="!archived" :disabled="saving" @click="archived = false; load()">最近</button>
      <button :aria-pressed="archived" :disabled="saving" @click="archived = true; load()">已归档</button>
    </div>
    <p v-if="error" role="alert">{{ error }} <button @click="load">刷新</button></p>
    <p v-else-if="loading">正在查找…</p>
    <p v-else-if="!entries.length">{{ query ? '没有找到相关会话' : '暂无会话' }}</p>
    <div v-for="[label, items] in groups" :key="label">
      <small>{{ label }}</small>
      <div v-for="item in items" :key="item.conversationId" class="entry">
        <a :href="link(item)" :aria-current="current === item.conversationId ? 'page' : undefined">{{ item.title }}</a>
        <small v-if="item.snippet">{{ item.snippet }}</small>
        <div v-if="editing === item.conversationId">
          <input v-model="title" maxlength="80" aria-label="新标题" :disabled="saving"
            @keydown.enter.prevent="title.trim() && update(item.conversationId, { title })">
          <button :disabled="!title.trim() || saving" @click="update(item.conversationId, { title })">保存</button>
          <button @click="editing = ''">取消</button>
        </div>
        <div v-else-if="removing === item.conversationId">
          <small>会话和关联任务将永久删除。</small>
          <button class="danger" :disabled="saving" @click="update(item.conversationId)">确认删除</button>
          <button @click="removing = ''">取消</button>
        </div>
        <div v-else-if="!fileChat">
          <button @click="editing = item.conversationId; title = item.title; removing = ''">重命名</button>
          <button :disabled="saving" @click="update(item.conversationId, { pinned: !item.pinned })">{{ item.pinned ? '取消置顶' : '置顶' }}</button>
          <button :disabled="saving" @click="update(item.conversationId, { archived: !archived })">{{ archived ? '取消归档' : '归档' }}</button>
          <button class="danger" @click="removing = item.conversationId; editing = ''">删除</button>
        </div>
      </div>
    </div>
  </dialog>
</template>

<style scoped>
.history { color: var(--accent); background: var(--soft); margin: -16px 0 20px; font-weight: 600 }
dialog { width: min(440px,94%); height: min(680px,85dvh); border: 1px solid var(--line); border-radius: 16px; background: var(--surface); color: var(--ink); padding: 18px }
dialog::backdrop { background: #13232466 }
.heading { display: flex; align-items: center; justify-content: space-between; font-size: 18px }
input { display: block; width: 100%; cursor: text; border-radius: 10px; border: 1px solid var(--line); padding: 10px; margin: 8px 0; background: var(--side) }
.tabs { display: flex; gap: 6px; margin: 12px 0 18px }
dialog button { font-size: 14px; padding: 7px 9px; color: var(--muted) }
[aria-pressed=true] { background: var(--soft); color: var(--accent) }
.entry { border-bottom: 1px solid var(--line); padding: 10px 0; margin-bottom: 10px; overflow-wrap: anywhere }
.entry a { text-decoration: none; color: var(--ink); font-weight: 600 }
a[aria-current], .entry a:hover { color: var(--accent); text-decoration: underline }
.entry small { display: block; margin-top: 4px }
.entry .danger { color: #b64840 }
.dark .danger { color: #ff958d }
@media (max-width: 760px) {
  .history { grid-area: 1 / 2; margin: 0; font-size: 13px; padding: 6px }
}
</style>
