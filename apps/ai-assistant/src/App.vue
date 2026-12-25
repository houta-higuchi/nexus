<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue';
import RunControls from './RunControls.vue';
import { HttpError, observe, request, signOut, type Assistant, type Conversation, type Model, type Turn } from './api';

const username = ref('');
const assistants = ref<Assistant[]>([]);
const assistantId = ref('');
const assistant = computed(() => assistants.value.find(item => item.assistantId === assistantId.value));
const model = ref<Model>('auto');
const temporary = ref(false);
const conversationId = ref('');
const turns = ref<Turn[]>([]);
const current = computed(() => turns.value.at(-1));
const activeId = computed(() => current.value?.state === 'Running' ? current.value.runId : undefined);
const question = ref('');
const connection = ref('');
const busy = ref(false);
const error = ref('');
const feed = ref<HTMLElement>();
const input = ref<HTMLTextAreaElement>();
const dark = ref(matchMedia('(prefers-color-scheme: dark)').matches);
const suggestions = ['准备一次项目会议', '制定本周工作计划', '写一份汇报提纲'];
let closeStream: (() => void) | undefined;
let creating = crypto.randomUUID();
let pending: { key: string; id: string } | undefined;

function label(choice: Model) {
  return typeof choice === 'object' ? choice.model : { auto: '自动', fast: '快速', deep: '深度' }[choice];
}

function fail(reason: unknown) {
  if (reason instanceof HttpError && [401, 403, 404].includes(reason.status)) turns.value = [];
  error.value = reason instanceof HttpError ? reason.message : '连接中断，请刷新页面查看最新进度。';
  busy.value = false;
}

function sync() {
  const turn = turns.value.at(-1);
  busy.value = turn?.state === 'Running';
  nextTick(() => feed.value?.scrollTo({ top: feed.value.scrollHeight }));
  if (turn?.state === 'Failed') error.value = '回答未完成，请尝试缩小问题范围。';
}

function commandError(reason: unknown) {
  if (reason instanceof HttpError && [401, 403, 404].includes(reason.status)) {
    closeStream?.();
    fail(reason);
    return;
  }
  error.value = reason instanceof HttpError ? reason.message : '无法确认命令是否受理，请重试。';
}

function refresh(delay = 0) {
  closeStream?.();
  busy.value = true;
  const id = conversationId.value;
  let closed = false;
  const timer = setTimeout(async () => {
    try {
      const view = await request<Conversation>('/api/ai/conversations/' + encodeURIComponent(id));
      if (closed) return;
      connection.value = '';
      turns.value = view.turns;
      if (view.rejected) error.value = '此会话有 ' + view.rejected + ' 条排队追问未能启动。';
      watchTurn(view.queued);
    } catch (reason) {
      if (closed) return;
      if (reason instanceof HttpError && [401, 403, 404].includes(reason.status)) {
        connection.value = '';
        fail(reason);
      } else {
        connection.value = '连接中断，正在重新同步…';
        refresh(Math.min(5000, delay * 2 + 500));
      }
    }
  }, delay);
  closeStream = () => { closed = true; clearTimeout(timer); };
}

function watchTurn(queued = 0) {
  sync();
  const turn = turns.value.at(-1);
  if (turn?.state === 'Running') {
    closeStream = observe(turn, () => {
      if (turn.state === 'Running') sync();
      else refresh();
    }, reason => {
      if (reason instanceof HttpError && [401, 403, 404].includes(reason.status)) commandError(reason);
      else refresh(250);
    });
  } else if (queued) {
    connection.value = '正在核验排队追问…';
    refresh(300);
  }
}

function newChat() {
  closeStream?.();
  creating = crypto.randomUUID();
  pending = undefined;
  history.replaceState(null, '', location.pathname);
  turns.value = [];
  conversationId.value = '';
  question.value = '';
  error.value = '';
  busy.value = false;
  input.value?.focus();
}

async function load() {
  try {
    const user = await request<{ username: string }>('/bff/user');
    username.value = user.username;
    assistants.value = await request('/api/ai/assistants');
    assistantId.value = assistants.value[0]?.assistantId ?? '';
    const id = new URLSearchParams(location.search).get('conversation');
    if (id) {
      busy.value = true;
      const view = await request<Conversation>('/api/ai/conversations/' + encodeURIComponent(id));
      conversationId.value = view.conversationId;
      assistantId.value = view.assistantId;
      temporary.value = view.temporary;
      turns.value = view.turns;
      model.value = view.turns.at(-1)?.model ?? 'auto';
      watchTurn(view.queued);
    }
  } catch (reason) {
    if (!username.value && reason instanceof HttpError && reason.status === 401) {
      const path = location.pathname + location.search + location.hash;
      location.replace('/bff/login?returnUrl=' + encodeURIComponent(path));
    } else fail(reason);
  }
}

async function send() {
  const text = question.value.trim();
  if (!text || !assistant.value || busy.value) return;
  busy.value = true;
  error.value = '';
  try {
    if (!conversationId.value) {
      const created = await request<{ conversationId: string }>('/api/ai/conversations', {
        requestId: creating, assistantId: assistantId.value, temporary: temporary.value,
      });
      conversationId.value = created.conversationId;
      history.replaceState(null, '', '?conversation=' + encodeURIComponent(created.conversationId));
    }
    const parentMessageId = turns.value.findLast(turn => turn.state === 'Completed')?.outputMessageId;
    const data = { text, model: model.value, parentMessageId, intent: 'ask', scope: { mode: 'auto' } };
    const key = JSON.stringify(data);
    if (pending?.key !== key) pending = { key, id: crypto.randomUUID() };
    const ref = await request<Pick<Turn, 'runId' | 'inputMessageId'>>(
      '/api/ai/conversations/' + encodeURIComponent(conversationId.value) + '/messages',
      { requestId: pending.id, ...data },
    );
    turns.value.push({ ...ref, text, model: model.value, state: 'Running', segments: [], sequence: '0' });
    pending = undefined;
    question.value = '';
    watchTurn();
  } catch (reason) {
    fail(reason);
  }
}

async function logout() {
  try {
    await signOut();
    location.replace('/');
  } catch (reason) {
    fail(reason);
  }
}

onMounted(load);
onUnmounted(() => closeStream?.());
</script>

<template>
  <div class="workspace" :class="{ dark }">
    <aside>
      <div class="brand">
        <svg width="30" height="30" viewBox="0 0 32 32" aria-hidden="true">
          <path fill="currentColor" d="M2 10 16 2l14 8-14 8zM2 14l14 8 14-8v7l-14 8L2 21z"/>
        </svg>
        Nexus <small>AI 助手</small>
      </div>
      <button class="new" :disabled="busy" @click="newChat">＋ 新建会话</button>
      <section>
        <label>选择助手
          <select v-model="assistantId" :disabled="!!conversationId || busy" @change="model = 'auto'">
            <option v-for="item in assistants" :key="item.assistantId" :value="item.assistantId">{{ item.name }}</option>
          </select>
        </label>
        <label>模型模式
          <select v-model="model" :disabled="busy">
            <option v-for="choice in assistant?.models" :key="label(choice)" :value="choice">{{ label(choice) }}</option>
          </select>
        </label>
        <label class="temp">
          <input v-model="temporary" type="checkbox" :disabled="!!conversationId || busy">临时会话
        </label>
        <p>临时会话不读写长期记忆。</p>
      </section>
      <footer v-if="username">
        <b>{{ username[0] }}</b>{{ username }}
        <button @click="logout">退出</button>
      </footer>
    </aside>
    <main>
      <header>
        {{ temporary ? '临时会话' : '个人会话' }}
        <small>仅自己可见</small>
        <button aria-label="切换主题" @click="dark = !dark">{{ dark ? '☀' : '☾' }}</button>
      </header>
      <div ref="feed" class="feed">
        <article v-if="turns.length">
          <div v-for="turn in turns" :key="turn.runId">
            <div class="question">{{ turn.text }}</div>
            <small v-for="(text, i) in turn.additions" :key="i" class="addition">补充 · {{ text }}</small>
            <strong>{{ assistant?.name }}<small>{{ label(turn.model) }}</small></strong>
            <div class="reply" :class="{ running: turn.state === 'Running' }"><span
              v-for="(segment, index) in turn.segments" :key="index" data-segment>{{ segment.text }}</span></div>
            <small v-if="turn.state === 'Cancelled'">任务已停止</small>
          </div>
        </article>
        <div v-else class="welcome">
          <svg viewBox="0 0 158 88" width="158" aria-hidden="true" fill="none">
            <path d="M3 76C33 82 67 65 53 57C35 49 39 85 89 49" stroke="#71b5a1" stroke-width="2" stroke-dasharray="4 4"/>
            <path d="m65 36 74-30-22 65-17-21-10 14-2-18Z" fill="#3aa487"/>
            <path d="m65 36 74-30-51 40Z" fill="#79dec0"/>
            <path d="m88 46 51-40-39 44-10 14Z" fill="#147563"/>
            <path d="m100 50 39-44-22 65Z" fill="#55bc9b"/>
          </svg>
          <h1>今天想聊点什么？</h1>
          <div class="suggestions">
            <button v-for="text in suggestions" :key="text" @click="question = text; input?.focus()">{{ text }} ↗</button>
          </div>
        </div>
      </div>
      <form @submit.prevent="send">
        <div v-if="error" role="alert">{{ error }} <a href="">刷新</a></div>
        <small v-if="connection">{{ connection }}</small>
        <RunControls v-if="conversationId" :key="conversationId" :run-id="activeId" :text="question"
          @sent="text => { if (question.trim() === text) question = ''; error = '' }" @failed="commandError" />
        <div class="composer">
          <textarea ref="input" v-model="question" aria-label="输入问题" placeholder="输入问题，Shift + Enter 换行"
            rows="2" maxlength="8000" @keydown.enter.exact="!$event.isComposing && ($event.preventDefault(), send())"></textarea>
          <button v-if="!activeId" type="submit" aria-label="发送" :disabled="busy || !assistant || !question.trim()">↑</button>
        </div>
        <p>合成模型演示 · 请勿输入真实资料</p>
      </form>
    </main>
  </div>
</template>
