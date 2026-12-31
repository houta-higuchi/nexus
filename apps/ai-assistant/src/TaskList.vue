<script setup lang="ts">
import { computed, onUnmounted, ref, watch } from 'vue';
import { markRead, progress, request, type Task } from './api';

const props = defineProps<{ state?: Task['state']; fileChat?: boolean; canAck?: boolean }>();
const tasks = ref<Task[]>([]);
const unread = computed(() => tasks.value.filter(task => task.unread).length);
const dialog = ref<HTMLDialogElement>();
const error = ref('');
let timer: ReturnType<typeof setTimeout> | undefined;
let revision = 0;
let navigation = 0;
const loading = ref(false);

function clearTasks() {
  navigation++;
  revision++;
  clearTimeout(timer);
  tasks.value = [];
  loading.value = false;
}

function showTasks() {
  clearTasks();
  error.value = '';
  dialog.value?.showModal();
  void load();
}

async function load() {
  const current = ++revision;
  loading.value = true;
  clearTimeout(timer);
  try {
    const data = await request<Task[]>(props.fileChat ? '/api/ai/file-qa/tasks' : '/api/ai/tasks');
    if (revision !== current) return;
    tasks.value = data;
    error.value = '';
    if (data.some(task => task.state.startsWith('Waiting'))) timer = setTimeout(load, 2500);
  } catch {
    if (revision !== current) return;
    clearTasks();
    error.value = '无法查看任务，请稍后重试';
  } finally {
    if (revision === current) loading.value = false;
  }
}

async function open(task: Task, event: MouseEvent) {
  if (!task.unread || props.fileChat && !props.canAck) return;
  event.preventDefault();
  const ticket = ++navigation;
  const link = (event.currentTarget as HTMLAnchorElement).href;
  try {
    await markRead(task.runId, props.fileChat);
    if (ticket === navigation && dialog.value?.open) location.assign(link);
  } catch {
    if (ticket !== navigation) return;
    clearTasks();
    error.value = '无法确认已读，请刷新任务';
  }
}

watch(() => props.state, load, { immediate: true });
onUnmounted(clearTasks);
</script>

<template>
  <button class="tasks" @click="showTasks">
    我的任务 <span v-if="unread" aria-live="polite">{{ unread }}</span>
  </button>
  <dialog ref="dialog" aria-label="我的任务">
    <div>我的任务 <button @click="dialog?.close()">关闭</button></div>
    <p v-if="error" role="alert">{{ error }} <button @click="load">刷新</button></p>
    <p v-else-if="loading && !tasks.length">正在加载任务…</p>
    <p v-else-if="!tasks.length">暂无后台任务</p>
    <div v-for="task in tasks" :key="task.runId" class="item">
      <strong v-if="task.unread">任务已完成</strong>
      <p>{{ task.text }}</p>
      <small v-if="progress(task)">{{ progress(task) }}</small>
      <details v-else-if="task.state === 'Completed' && task.result">
        <summary>结果摘要</summary>
        <small>{{ task.result.length > 120 ? task.result.slice(0, 120) + '…' : task.result }}</small>
      </details>
      <small v-else-if="task.state === 'Cancelled'">任务已停止</small>
      <small v-else-if="task.state === 'Failed'">任务未完成</small>
      <small v-else>{{ task.state === 'Completed' ? '已完成' : '正在回答' }}</small>
      <a :href="(fileChat ? '?fileConversation=' : '?conversation=') + encodeURIComponent(task.conversationId) + '&branch=' + encodeURIComponent(task.runId)"
        @click="open(task, $event)">返回会话</a>
    </div>
  </dialog>
</template>

<style scoped>
.tasks { font-size: 14px; color: var(--accent); white-space: nowrap; padding: 6px }
.tasks + dialog + button { margin-left: 0 }
span { background: var(--accent); color: var(--surface); border-radius: 12px; padding: 2px 6px }
dialog { width: min(440px, 90%); max-height: 75dvh; border: 1px solid var(--line); border-radius: 16px; background: var(--surface); color: var(--ink) }
dialog::backdrop { background: #13232466 }
dialog > div:first-child { display: flex; align-items: center; justify-content: space-between; padding-bottom: 8px }
button { font-size: 14px }
.item { padding: 14px 0; border-top: 1px solid var(--line); overflow-wrap: anywhere }
p { margin: 6px 0 }
small, a { display: block; white-space: pre-wrap }
summary, a { font-size: 14px; padding-block: 10px; cursor: pointer; color: var(--accent) }
details small { background: var(--side); padding: 10px; border-radius: 8px }
</style>
