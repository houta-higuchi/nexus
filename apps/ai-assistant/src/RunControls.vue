<script setup lang="ts">
import { ref, watch } from 'vue';
import { request } from './api';

const labels = { steer: '补充已受理', followUp: '追问已排队', cancel: '停止请求已受理' };
const props = defineProps<{ fileChat?: boolean; fileActions?: string[]; runId?: string; waiting?: boolean; text: string }>();
const emit = defineEmits<{ sent: [text: string]; failed: [reason: unknown] }>();
const sending = ref(false);
const receipt = ref('');
let pending: { key: string; id: string } | undefined;

// 排队的追问一旦启动，不能把上一轮的命令回执带到新的执行。
watch(() => props.runId, id => {
  if (id) {
    pending = undefined;
    receipt.value = '';
  }
});

async function command(action: keyof typeof labels) {
  const { runId } = props;
  const text = action === 'cancel' ? undefined : props.text.trim();
  if (!runId || sending.value || text === '') return;
  const key = JSON.stringify([runId, action, text]);
  if (pending?.key !== key) pending = { key, id: crypto.randomUUID() };
  sending.value = true;
  receipt.value = '';
  try {
    await request((props.fileChat ? '/api/ai/file-qa/runs/' : '/api/ai/runs/') + encodeURIComponent(runId) + '/commands', {
      action, text, requestId: pending.id,
    });
    if (props.runId && props.runId !== runId) return;
    pending = undefined;
    receipt.value = labels[action];
    if (text) emit('sent', text);
  } catch (reason) {
    if (props.runId === runId) emit('failed', reason);
  } finally {
    sending.value = false;
  }
}
</script>

<template>
  <small role="status">{{ receipt }}</small>
  <div v-if="runId" class="controls">
    <button v-if="!fileChat || fileActions?.includes('FileQa.Steer')" type="button" :disabled="sending || !text.trim()" @click="command('steer')">立即补充</button>
    <button v-if="!fileChat && !waiting" type="button" :disabled="sending || !text.trim()" @click="command('followUp')">完成后发送</button>
    <button v-if="!fileChat || fileActions?.includes('FileQa.Cancel')" type="button" :disabled="sending" @click="command('cancel')">停止任务</button>
  </div>
</template>

<style scoped>
.controls { display: flex; flex-wrap: wrap; gap: 6px; margin: 8px 0; font-size: 14px }
.controls button { padding: 6px 10px; border: 1px solid var(--line); color: var(--accent) }
.controls button:last-child { margin-left: auto; color: var(--ink) }
</style>
