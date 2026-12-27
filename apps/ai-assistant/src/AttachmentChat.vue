<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue';
import { request } from './api';
import PrivateAttachments from './PrivateAttachments.vue';
import OriginalDownload from './OriginalDownload.vue';

type Evidence = { evidenceId: string; first: number; last: number; excerpt?: string };
type Result = { status: 'waiting' | 'failed' | 'cancelled' } |
  { status: 'completed'; answer: string; evidence: Evidence[] };
type Turn = { runId: string; text: string; result?: Result };
type History = { fileName: string; version: number; expiresAt: number; turns: Turn[] };

const props = defineProps<{ id: string }>();
const root = '/api/ai/private-attachments';
const conversation = root + '/conversations/' + props.id;
const view = ref<History>();
const actions = ref<string[]>([]);
const question = ref('');
const busy = ref(false);
const error = ref(false);
const feed = ref<HTMLElement>();
const preview = ref<{ id: string; lines: string[] }>();
const waiting = computed(() => view.value?.turns.some(t => t.result?.status === 'waiting'));
const can = (action: string) => actions.value.includes(action);
const run = (turn: Turn) => root + '/runs/' + encodeURIComponent(turn.runId);
const source = (turn: Turn, item: Evidence) => run(turn) + '/evidence/' + encodeURIComponent(item.evidenceId);
const lifetime = new AbortController();
let timer: number | undefined;
let expiry: number | undefined;

function fresh() {
  lifetime.signal.throwIfAborted();
  if (!view.value || view.value.expiresAt <= Date.now()) throw Error();
}

function clear() {
  lifetime.abort();
  window.clearTimeout(expiry);
  window.clearTimeout(timer);
  view.value = undefined;
  actions.value = [];
  preview.value = undefined;
  question.value = '';
  error.value = true;
}

async function replay(turn: Turn): Promise<Result> {
  const response = await fetch(run(turn) + '/events', {
    headers: { Accept: 'text/event-stream' }, cache: 'no-store', redirect: 'error', signal: lifetime.signal,
  });
  if (!response.ok || !response.headers.get('content-type')?.startsWith('text/event-stream')) throw Error();
  // 本契约只返回一个完整快照，流随后关闭。等待中的任务再按 Result 读取。
  const event = /^id: 1\nevent: result\ndata: ([^\n]+)\n\n$/.exec((await response.text()).replaceAll('\r\n', '\n'));
  if (!event) throw Error();
  return JSON.parse(event[1]);
}

async function sync() {
  window.clearTimeout(timer);
  try {
    if (!view.value || !can('Result')) return;
    for (const turn of view.value.turns) {
      if (turn.result && turn.result.status !== 'waiting') continue;
      fresh();
      const result = !turn.result && can('Replay') ? await replay(turn) : await request<Result>(run(turn));
      fresh();
      // 停止回执可能先于已发出的查询到达。
      if (!turn.result || turn.result.status === 'waiting') turn.result = result;
    }
    await nextTick();
    feed.value?.scrollTo({ top: feed.value.scrollHeight });
    if (waiting.value) timer = window.setTimeout(sync, 1500);
  } catch { clear(); }
}

async function act(action: string, submit: () => Promise<void>) {
  if (!can(action) || busy.value) return;
  busy.value = true;
  try { fresh(); await submit(); }
  catch { clear(); }
  finally { busy.value = false; }
}

function ask() {
  const text = question.value.trim();
  if (!text || waiting.value) return;
  void act('Ask', async () => {
    const { runId } = await request<{ runId: string }>(conversation + '/messages', { requestId: crypto.randomUUID(), text });
    fresh();
    question.value = '';
    view.value!.turns.push({ runId, text });
    await sync();
  });
}

function cancel(turn: Turn) {
  void act('Cancel', async () => {
    const receipt = await request<{ status: string }>(run(turn) + '/cancel', { requestId: crypto.randomUUID() });
    fresh();
    if (receipt.status === 'cancelled') turn.result = { status: 'cancelled' };
    else await sync();
  });
}

function reuse() {
  void act('Reuse', async () => {
    const { conversationId } = await request<{ conversationId: string }>(conversation + '/reuse', { requestId: crypto.randomUUID() });
    fresh();
    location.assign('?attachment=' + encodeURIComponent(conversationId));
  });
}

function show(turn: Turn, item: Evidence) {
  void act('Preview', async () => {
    preview.value = undefined;
    const id = source(turn, item);
    const { lines } = await request<{ lines: string[] }>(id + '/preview');
    fresh();
    preview.value = { id, lines };
  });
}

function restore(event: PageTransitionEvent) {
  if (event.persisted) location.reload();
}

onMounted(async () => {
  window.addEventListener('pagehide', clear);
  window.addEventListener('pageshow', restore);
  try {
    const response = await fetch(conversation, { cache: 'no-store', redirect: 'error', signal: lifetime.signal });
    if (!response.ok) throw Error();
    const history: History = await response.json();
    const remaining = history.expiresAt - Date.now();
    lifetime.signal.throwIfAborted();
    if (!Number.isSafeInteger(history.expiresAt) || remaining <= 0 || !history.fileName || history.version !== 1) throw Error();
    expiry = window.setTimeout(clear, remaining);
    actions.value = response.headers.get('X-Nexus-Actions')?.split(',').map(item => item.trim()) ?? [];
    view.value = { ...history, turns: history.turns.map(({ runId, text }) => ({ runId, text })) };
    await sync();
  } catch { clear(); }
});
onUnmounted(() => {
  window.removeEventListener('pagehide', clear);
  window.removeEventListener('pageshow', restore);
  clear();
});
</script>

<template>
  <div ref="feed" class="feed">
    <div v-if="error" class="welcome" role="alert">附件不可用，请重新确认权限和有效期。</div>
    <div v-else-if="!view" class="welcome" role="status">正在核对附件…</div>
    <div v-else-if="!view.turns.length" class="welcome">
      <h1>想了解附件中的哪些内容？</h1>
      <small>本次问答仅使用下方选中的版本。</small>
    </div>
    <article v-else>
      <div v-for="turn in view.turns" :key="turn.runId">
        <p class="question">{{ turn.text }}</p>
        <div v-if="turn.result?.status === 'completed'" class="reply">
          <div>{{ turn.result.answer }}</div>
          <div v-for="item in turn.result.evidence" :key="item.evidenceId" class="evidence">
            <strong>{{ view.fileName }} · V{{ view.version }}</strong>
            <small>第 {{ item.first }}{{ item.last !== item.first ? '–' + item.last : '' }} 行</small>
            <button v-if="can('Preview')" :disabled="busy" @click="show(turn, item)">预览原文</button>
            <OriginalDownload v-if="can('Download')" :url="source(turn, item) + '/download'"
              :expires-at="view.expiresAt" @denied="clear" />
            <div v-if="preview?.id === source(turn, item)" class="lines" role="region" aria-label="原文预览">
              <div v-for="(line, i) in preview.lines" :key="i"><small>{{ item.first + i }}</small><span>{{ line }}</span></div>
              <button @click="preview = undefined">关闭预览</button>
            </div>
            <div v-else-if="item.excerpt && !turn.result.answer.includes(item.excerpt)" class="lines">{{ item.excerpt }}</div>
          </div>
        </div>
        <p v-else-if="turn.result?.status === 'waiting'" role="status">
          <span>正在等待回答</span>
          <button v-if="can('Cancel')" :disabled="busy" @click="cancel(turn)">停止任务</button>
        </p>
        <p v-else-if="turn.result">{{ turn.result.status === 'cancelled' ? '任务已停止' : '回答未完成' }}</p>
      </div>
    </article>
  </div>
  <form v-if="view" @submit.prevent="ask">
    <div class="selection" role="region" aria-label="仅选中资料">
      <strong>仅选中资料</strong>
      <span>{{ view.fileName }} · V{{ view.version }}</span>
      <small>{{ new Date(view.expiresAt).toLocaleString() }} 到期</small>
      <button v-if="can('Reuse')" type="button" :disabled="busy" @click="reuse">在新会话复用</button>
    </div>
    <div v-if="can('Ask')" class="composer">
      <textarea v-model="question" aria-label="输入问题" placeholder="仅询问此附件，Shift + Enter 换行"
        rows="2" maxlength="8000" :disabled="busy" @keydown.enter.exact="!$event.isComposing && ($event.preventDefault(), ask())"></textarea>
      <button type="submit" aria-label="发送" :disabled="busy || waiting || !question.trim()">↑</button>
    </div>
    <p>仅限合成资料 · 请勿输入真实资料</p>
  </form>
  <PrivateAttachments silent />
</template>

<style scoped>
.evidence { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; border-top: 1px solid var(--line);
  padding-top: 10px; margin-top: 14px; font-size: 14px }
.evidence button, .selection button { color: var(--accent); padding: 5px 8px }
.lines { width: 100%; background: var(--side); border-radius: 8px; padding: 12px }
.lines small { margin-right: 10px }
</style>
