<script setup lang="ts">
import { ref } from 'vue';
import { useViewport } from './stores/viewport';
import { HttpError, request } from './api';

const props = defineProps<{ runId: string }>();
const emit = defineEmits<{ denied: [error: HttpError] }>();
const viewport = useViewport();
const vReveal = {
  mounted(element: HTMLElement) {
    if (viewport.mobile) element.scrollIntoView({ block: 'nearest' });
  },
};
const ratingOpen = ref(false);
const rating = ref('');
const opened = ref(false);
const busy = ref(false);
const category = ref('');
const correction = ref('');
const receipt = ref('');
const error = ref('');
let pending: { key: string; requestId: string } | undefined;

async function submit() {
  if (!category.value || busy.value || receipt.value) return;
  const data = { category: category.value, correction: correction.value.trim() || undefined };
  const key = JSON.stringify(data);
  if (pending?.key !== key) pending = { key, requestId: crypto.randomUUID() };
  busy.value = true;
  error.value = '';
  try {
    const result = await request<{ feedbackId: string }>(
      '/api/ai/runs/' + encodeURIComponent(props.runId) + '/feedback',
      { requestId: pending.requestId, ...data },
    );
    receipt.value = result.feedbackId;
    correction.value = '';
    pending = undefined;
  } catch (reason) {
    if (reason instanceof HttpError && [401, 403, 404].includes(reason.status)) emit('denied', reason);
    else error.value = '无法确认反馈是否已提交，请重试。';
  } finally {
    busy.value = false;
  }
}
</script>

<template>
  <button v-if="viewport.mobile" class="report" :aria-expanded="ratingOpen" @click="ratingOpen = !ratingOpen">评价</button>
  <button v-if="!receipt && !opened" class="report" @click="opened = true">反馈问题</button>
  <div v-if="viewport.mobile && ratingOpen" v-reveal class="rating" role="group" aria-label="回答评价">
    <button v-for="choice in ['有帮助', '没帮助']" :key="choice" :aria-pressed="rating === choice"
      @click="rating = rating === choice ? '' : choice">{{ choice }}</button>
    <small>评价仅在当前页面可见</small>
  </div>
  <small v-if="receipt" role="status">已提交反馈 · 编号 {{ receipt }}</small>
  <form v-else-if="opened" v-reveal aria-label="回答反馈" @submit.prevent="submit">
    <label>错误类别
      <select v-model="category" required :disabled="busy">
        <option disabled value="">请选择</option>
        <option value="citation">引用错误</option>
        <option value="factual">事实错误</option>
        <option value="incomplete">回答不完整</option>
        <option value="other">其他问题</option>
      </select>
    </label>
    <label>修正建议（选填）
      <textarea v-model="correction" rows="3" maxlength="1000" :disabled="busy" placeholder="建议仅对获准人员可见，请勿填写敏感信息。"></textarea>
    </label>
    <div v-if="error" role="alert">{{ error }}</div>
    <div>
      <button type="button" :disabled="busy" @click="opened = false">取消</button>
      <button type="submit" :disabled="busy || !category">{{ busy ? '正在提交…' : '提交反馈' }}</button>
    </div>
  </form>
</template>

<style scoped>
.report { color: var(--accent); font-size: 13px; padding: 5px 0 }
form { margin: 10px 0; width: min(100%, 420px); background: var(--side); border-radius: 12px; padding: 14px }
label { display: block; margin-bottom: 12px; font-size: 14px }
textarea { display: block; width: 100%; margin-top: 6px; padding: 8px; background: var(--surface); border: 1px solid var(--line); border-radius: 9px }
textarea:focus { border-color: var(--accent) }
form > div:last-child { text-align: right }
button[type=submit] { font-size: 14px; width: auto; height: auto; padding: 8px 14px; border-radius: 10px }
@media (max-width: 760px) {
  .rating { display: flex; align-items: center; flex-wrap: wrap; gap: 8px; margin-block: 6px }
  .rating button { font-size: 14px; background: var(--side); color: var(--muted) }
  .rating button[aria-pressed=true] { background: var(--soft); color: var(--accent); box-shadow: inset 0 0 0 1px }
  .report { padding-right: 10px }
  [role=status] { display: block }
  select, textarea { font-size: 16px }
}
</style>
