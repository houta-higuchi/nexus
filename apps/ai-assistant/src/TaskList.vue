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

async function load() {
  const current = ++revision;
  clearTimeout(timer);
  try {
    const data = await request<Task[]>(props.fileChat ? '/api/ai/file-qa/tasks' : '/api/ai/tasks');
    if (revision !== current) return;
    tasks.value = data;
    error.value = '';
    if (data.some(task => task.state.startsWith('Waiting'))) timer = setTimeout(load, 2500);
  } catch {
    if (revision !== current) return;
    tasks.value = [];
    error.value = '无法查看任务，请稍后重试';
  }
}

async function open(task: Task, event: MouseEvent) {
  if (!task.unread || props.fileChat && !props.canAck) return;
  event.preventDefault();
  const link = (event.currentTarget as HTMLAnchorElement).href;
  try {
    await markRead(task.runId, props.fileChat);
    location.assign(link);
  } catch {
    error.value = '无法确认已读，请刷新任务';
  }
}

watch(() => props.state, load, { immediate: true });
onUnmounted(() => { revision++; clearTimeout(timer); });
</script>

<template>
  <button class="tasks" @click="dialog?.showModal(); load()">
    我的任务 <span v-if="unread" aria-live="polite">{{ unread }}</span>
  </button>
  <dialog ref="dialog" aria-label="我的任务">
    <div>我的任务 <button @click="dialog?.close()">关闭</button></div>
    <p v-if="error" role="alert">{{ error }} <button @click="load">刷新</button></p>
    <p v-else-if="!tasks.length">暂无后台任务</p>
    <div v-for="task in tasks" :key="task.runId" class="item">
      <strong v-if="task.unread">任务已完成</strong>
      <p>{{ task.text }}</p>
      <small>{{ progress(task) || task.result || (task.state === 'Completed' ? '已完成' : '任务已停止') }}</small>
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
dialog > div:first-child { display: flex; align-items: center }
button { font-size: 14px }
.item { padding: 14px 0; border-top: 1px solid var(--line); overflow-wrap: anywhere }
p { margin: 6px 0 }
small, a { display: block; white-space: pre-wrap }
a { font-size: 14px; margin-top: 10px }
</style>
