<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue';
import AttachmentChat from './AttachmentChat.vue';
import PrivateAttachments from './PrivateAttachments.vue';
import PersonalMemory from './PersonalMemory.vue';
import AnswerFeedback from './AnswerFeedback.vue';
import ConversationLibrary from './ConversationLibrary.vue';
import TaskList from './TaskList.vue';
import FileLocation from './FileLocation.vue';
import CitationButton from './CitationButton.vue';
import RunControls from './RunControls.vue';
import { useBranches } from './branches';
import { progress, HttpError, observe, readFileConversation, request, signOut, type Assistant, type Conversation, type LaunchFile, type Model, type RunSnapshot, type Scope, type Turn } from './api';

const username = ref('');
const demo = ref(false);
const attachment = ref('');
const canUpload = ref(false);
const attachmentOnly = computed(() => canUpload.value && !assistant.value && !attachment.value);

async function upload(file: File) {
  if (file.size < 1 || file.size > 1048576 || file.name.length > 128 || file.name.trim() !== file.name ||
      !/\.txt$/i.test(file.name) || file.name.startsWith('.') || /[\p{Cc}\p{Cf}\\/:*?"<>|]/u.test(file.name)) throw Error();
  const data = new Uint8Array(await file.arrayBuffer());
  const text = new TextDecoder('utf-8', { fatal: true }).decode(data);
  if (!text || text.includes('\0')) throw Error();
  let binary = '';
  for (let i = 0; i < data.length; i += 8192) binary += String.fromCharCode(...data.subarray(i, i + 8192));
  if (!canUpload.value || blocked.value || conversationId.value) return;
  busy.value = true;
  try {
    const result = await request<{ conversationId: string }>('/api/ai/private-attachments', {
      requestId: crypto.randomUUID(), fileName: file.name, content: btoa(binary),
    });
    if (!/^[a-f0-9-]{36}$/.test(result.conversationId)) throw Error();
    location.assign('?attachment=' + result.conversationId);
  } catch {
    canUpload.value = false;
    error.value = '无法上传附件，请刷新后重新确认权限。';
    busy.value = false;
  }
}
const assistants = ref<Assistant[]>([]);
const assistantId = ref('');
const assistant = computed(() => assistants.value.find(item => item.assistantId === assistantId.value));
const skill = ref('');
const model = ref<Model>('auto');
const scope = ref<Scope>({ mode: 'auto' });
const bases = computed(() => assistant.value?.knowledgeBases ?? []);
const selectedBases = computed({
  get: () => scope.value.mode === 'knowledgeBases' ? scope.value.knowledgeBaseIds : [],
  set: (ids: string[]) => {
    const latestFileId = scope.value.mode === 'knowledgeBases' ? scope.value.latestFileId : undefined;
    scope.value = { mode: 'knowledgeBases', knowledgeBaseIds: ids, latestFileId };
  },
});
const emptyScope = computed(() => scope.value.mode === 'knowledgeBases' && !selectedBases.value.length);
const scopeChoice = computed<Scope | 'all' | 'custom'>({
  get() {
    if (scope.value.mode !== 'knowledgeBases') return scope.value;
    return selectedBases.value.length === bases.value.length ? 'all' : 'custom';
  },
  set(choice) {
    if (choice === 'all') selectedBases.value = bases.value.map(item => item.id);
    else if (choice === 'custom') selectedBases.value = [];
    else scope.value = choice;
  },
});
const launchFiles = ref<LaunchFile[]>();
const blocked = ref(false);
const fileChat = ref(false);
const api = computed(() => fileChat.value ? '/api/ai/file-qa' : '/api/ai');
const fileActions = ref<string[]>([]);
const canAsk = computed(() => fileChat.value ? fileActions.value.includes('FileQa.Ask') : !!assistant.value);
const pinned = computed<Scope | undefined>(() => launchFiles.value && ({
  mode: 'selectedOnly',
  files: launchFiles.value.map(({ fileId, versionId }) => ({ fileId, versionId })),
}));
const selections = [['A'], ['B'], ['A', 'B']].map(ids => ({
  label: '仅 ' + ids.join('、'),
  scope: { mode: 'selectedOnly', files: ids.map(fileId => ({ fileId, versionId: 'v1' })) },
}));
selections.push({
  label: '仅合成设备手册 V3',
  scope: { mode: 'selectedOnly', files: [{ fileId: 'sample-manual', versionId: 'v3' }] },
});
const kinds = { fact: '事实', inference: '推断', gap: '缺证' };
const temporary = ref(false);
const conversationId = ref('');
const turns = ref<Turn[]>([]);
const { selected, editing, leaves, visible, branchFor, select } = useBranches(turns);
const current = computed(() => fileChat.value ? visible.value.at(-1) : turns.value.at(-1));
const waiting = computed(() => current.value?.state === 'WaitingForTask' || current.value?.state === 'WaitingForUser');
const canSteerFile = computed(() => fileChat.value && waiting.value && fileActions.value.includes('FileQa.Steer'));
const activeId = computed(() => current.value?.state === 'Running' || waiting.value ? current.value?.runId : undefined);
const question = ref('');
const connection = ref('');
const busy = ref(true);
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

function reselect(reason?: unknown) {
  closeStream?.();
  blocked.value = true;
  fileActions.value = [];
  question.value = '';
  pending = undefined;
  editing.value = undefined;
  launchFiles.value = undefined;
  turns.value = [];
  error.value = reason instanceof HttpError && reason.code === 'Recheck' ? reason.message : '无法确认所选文件或版本，请返回 File Admin 重新选择。';
  busy.value = false;
}

function fail(reason: unknown) {
  if (fileChat.value && (!(reason instanceof HttpError) || reason.status !== 409) ||
      launchFiles.value && reason instanceof HttpError && [400, 401, 403, 404].includes(reason.status)) {
    reselect();
    return;
  }
  if (reason instanceof HttpError && [401, 403, 404].includes(reason.status)) turns.value = [];
  error.value = reason instanceof HttpError ? reason.message : '连接中断，请刷新页面查看最新进度。';
  busy.value = false;
}

function sync() {
  const turn = current.value;
  busy.value = !!activeId.value;
  nextTick(() => feed.value?.scrollTo({ top: feed.value.scrollHeight }));
  if (turn?.state === 'Failed' && !turn.reason) error.value = '回答未完成，请尝试缩小问题范围。';
}

let lastSupplement = 0;
async function commandSent(text: string) {
  if (question.value.trim() === text) question.value = '';
  error.value = '';
  const turn = current.value;
  if (!fileChat.value || !turn) return;
  const id = conversationId.value;
  const version = ++lastSupplement;
  try {
    const { view, actions } = await readFileConversation(id);
    if (version !== lastSupplement || blocked.value || current.value !== turn) return;
    const updated = view.turns.find(t => t.runId === turn.runId && t.inputMessageId === turn.inputMessageId);
    if (!updated || view.conversationId !== id) return reselect();
    fileActions.value = actions;
    turn.text = updated.text;
  } catch (reason) {
    if (version === lastSupplement && current.value === turn) reselect(reason);
  }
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
      if (fileChat.value && current.value) {
        const turn = current.value;
        const snapshot = await request<RunSnapshot>(api.value + '/runs/' + encodeURIComponent(turn.runId));
        if (closed) return;
        if (snapshot.runId !== turn.runId || snapshot.inputMessageId !== turn.inputMessageId) return reselect();
        Object.assign(turn, snapshot);
        watchTurn();
        return;
      }
      const view = await request<Conversation>('/api/ai/conversations/' + encodeURIComponent(id));
      if (closed) return;
      connection.value = '';
      const previous = current.value?.runId;
      turns.value = view.turns;
      if (current.value && current.value.runId !== previous) {
        const draft = question.value;
        selectBranch(current.value);
        question.value = draft;
      }
      if (view.rejected) error.value = '此会话有 ' + view.rejected + ' 条排队追问未能启动。';
      watchTurn(view.queued);
    } catch (reason) {
      if (closed) return;
      if (fileChat.value) return reselect(reason);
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
  const turn = current.value;
  if (turn?.state === 'Running') {
    closeStream = observe(turn, () => {
      if (turn.state === 'Running') sync();
      else refresh();
    }, reason => {
      if (fileChat.value) {
        turn.segments = [];
        if (reason instanceof HttpError && reason.status !== 410) return reselect(reason);
      }
      if (reason instanceof HttpError && [401, 403, 404].includes(reason.status)) commandError(reason);
      else refresh(250);
    }, api.value);
  } else if (waiting.value) {
    refresh(1000);
  } else if (queued) {
    connection.value = '正在核验排队追问…';
    refresh(300);
  }
}

function switchBranch(turn?: Turn) {
  if (!fileChat.value || !turn) return selectBranch(turn);
  // Re-enter through FileQa.Read before showing another branch, even if its turns are in memory.
  const url = new URL(location.href);
  url.searchParams.set('branch', turn.runId);
  closeStream?.();
  busy.value = true;
  turns.value = [];
  launchFiles.value = undefined;
  question.value = '';
  location.replace(url);
}

function selectBranch(turn?: Turn) {
  select(turn);
  question.value = '';
  error.value = '';
  scope.value = pinned.value ?? turn?.scope ?? { mode: 'auto' };
  skill.value = '';
  model.value = turn?.model ?? 'auto';
  nextTick(() => feed.value?.scrollTo({ top: feed.value.scrollHeight }));
}

function edit(turn: Turn) {
  editing.value = turn;
  question.value = turn.text;
  model.value = turn.model ?? 'auto';
  scope.value = turn.scope;
  input.value?.focus();
}

function newChat() {
  skill.value = '';
  launchFiles.value = undefined;
  blocked.value = false;
  select();
  scope.value = { mode: 'auto' };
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

const openingLatest = ref(false);
async function openLatest(fileId: string) {
  if (openingLatest.value || blocked.value || !fileActions.value.includes('FileQa.Latest')) return;
  openingLatest.value = true;
  try {
    const result = await request<{ conversationId: string }>(
      '/api/ai/file-qa/conversations/' + encodeURIComponent(conversationId.value) + '/latest',
      { fileId, requestId: crypto.randomUUID() });
    location.assign('?fileConversation=' + encodeURIComponent(result.conversationId));
  } catch (reason) {
    openingLatest.value = false;
    error.value = reason instanceof HttpError ? reason.message : '无法核对资料，请稍后重试。';
  }
}

function askLatest(file: LaunchFile) {
  if (busy.value || blocked.value || !bases.value.length) return;
  newChat();
  scope.value = {
    mode: 'knowledgeBases', knowledgeBaseIds: bases.value.map(base => base.id), latestFileId: file.fileId,
  };
}

async function load() {
  const params = new URLSearchParams(location.search);
  const launchId = params.get('launch');
  const opening = launchId !== null;
  if (['fileId', 'versionId', 'files', 'launchId'].some(key => params.has(key)) ||
      (opening && (params.size !== 1 || location.hash || !/^[a-f0-9-]{36}$/.test(launchId)))) {
    reselect();
    return;
  }
  try {
    const user = await request<{ username: string; demo?: boolean; permissions?: string[] }>('/bff/user');
    username.value = user.username;
    demo.value = user.demo === true;
    if (!demo.value && (opening || params.has('fileConversation'))) {
      fileChat.value = true;
      let id = params.get('fileConversation');
      if (opening) {
        history.replaceState(null, '', location.pathname);
        const created = await request<{ conversationId: string }>('/api/ai/file-qa/launches/redeem', {
          requestId: creating, launchId,
        });
        id = created.conversationId;
      }
      if (!id || !/^[a-f0-9-]{36}$/.test(id)) return reselect();
      const { view, actions } = await readFileConversation(id);
      if (view.conversationId !== id || view.mode !== 'selectedOnly' || !Array.isArray(view.launchFiles) ||
        view.launchFiles.length < 1 || view.launchFiles.length > 10 ||
        new Set(view.launchFiles.map(f => f.fileId + '/' + f.versionId)).size !== view.launchFiles.length ||
        !view.launchFiles.every(f => f.fileName && f.fileId && f.versionId && Number.isInteger(f.version) && f.version > 0))
        return reselect();
      history.replaceState(null, '', '?fileConversation=' + id);
      fileActions.value = actions;
      launchFiles.value = view.launchFiles.map(f => ({ ...f, title: f.fileName }));
      conversationId.value = id;
      assistantId.value = view.assistantId;
      temporary.value = view.temporary;
      turns.value = view.turns;
      selectBranch(branchFor(params.get('branch')) ?? leaves.value.at(-1));
      watchTurn();
      return;
    }
    if (!demo.value && params.has('attachment')) {
      const id = params.get('attachment')!;
      if (params.size !== 1 || location.hash || !/^[a-f0-9-]{36}$/.test(id)) return reselect();
      attachment.value = id;
      return;
    }
    canUpload.value = !demo.value && !params.size && Array.isArray(user.permissions) &&
      user.permissions.includes('Attachment.Upload');
    try {
      assistants.value = await request('/api/ai/assistants');
    } catch (reason) {
      if (canUpload.value && reason instanceof HttpError && [403, 404].includes(reason.status)) {
        busy.value = false;
        return;
      }
      throw reason;
    }
    assistantId.value = assistants.value[0]?.assistantId ?? '';
    let id = params.get('conversation');
    if (opening) {
      const created = await request<{ conversationId: string }>('/api/ai/conversations', {
        requestId: creating, assistantId: assistantId.value, launchId,
      });
      id = created.conversationId;
      if (!id) return reselect();
    }
    if (id) {
      const view = await request<Conversation>('/api/ai/conversations/' + encodeURIComponent(id));
      if (opening || view.launchFiles !== undefined) {
        const files = view.launchFiles;
        if (!Array.isArray(files) || !files.length || !files.every(f => f.title && f.fileId && f.versionId)) {
          return reselect();
        }
        launchFiles.value = files;
        if (opening) history.replaceState(null, '', '?conversation=' + encodeURIComponent(id));
      }
      conversationId.value = view.conversationId;
      assistantId.value = view.assistantId;
      temporary.value = view.temporary;
      turns.value = view.turns;
      const branch = new URLSearchParams(location.search).get('branch');
      const target = branchFor(branch);
      selectBranch(target ?? (activeId.value ? current.value : leaves.value.at(-1)));
      if (view.rejected) error.value = '此会话有 ' + view.rejected + ' 条排队追问未能启动。';
      watchTurn(view.queued);
      if (branch && target) {
        await nextTick();
        const message = document.getElementById('message-' + branch);
        message?.focus({ preventScroll: true });
        message?.scrollIntoView({ block: 'center' });
      }
    } else busy.value = false;
  } catch (reason) {
    if (!username.value && reason instanceof HttpError && reason.status === 401) {
      const path = location.pathname + location.search + location.hash;
      location.replace('/bff/login?returnUrl=' + encodeURIComponent(path));
    } else if (fileChat.value || opening || (params.has('conversation') && reason instanceof HttpError && reason.status === 403)) {
      reselect(reason);
    } else {
      blocked.value = true;
      fail(reason);
    }
  }
}

async function ensureConversation() {
  if (!conversationId.value) {
    const created = await request<{ conversationId: string }>('/api/ai/conversations', {
      requestId: creating, assistantId: assistantId.value, temporary: temporary.value,
    });
    conversationId.value = created.conversationId;
    history.replaceState(null, '', '?conversation=' + encodeURIComponent(created.conversationId));
  }
  return conversationId.value;
}

async function submit(data: object) {
  const key = JSON.stringify(data);
  if (pending?.key !== key) pending = { key, id: crypto.randomUUID() };
  const result = await request<Pick<Turn, 'runId' | 'inputMessageId'>>(
    api.value + '/conversations/' + encodeURIComponent(conversationId.value) + '/messages',
    { requestId: pending.id, ...data },
  );
  pending = undefined;
  return result;
}

function describeScope(source: Scope) {
  if (source.mode === 'auto') return '自动范围（仅重新执行获准的只读查询）';
  if (source.mode === 'knowledgeBases') {
    const names = source.knowledgeBaseIds.map(id => bases.value.find(item => item.id === id)?.name ?? id);
    return names.join('、') + (source.latestFileId ? ' · ' + source.latestFileId + ' 最新版' : '（重新核对版本）');
  }
  return source.files.map(({ fileId, versionId }) => {
    const file = launchFiles.value?.find(item => item.fileId === fileId && item.versionId === versionId);
    if (fileChat.value && file) return file.title + ' · V' + file.version;
    const name = file?.title ??
      (fileId === 'sample-manual' ? '合成设备手册' : fileId);
    return name + ' · ' + versionId;
  }).join('、');
}

async function derive(turn: Turn, intent: 'regenerate' | 'reanalyze') {
  if (busy.value || blocked.value || !turn.outputMessageId) return;
  if (intent === 'reanalyze' && !window.confirm('确认按原提问和以下范围重新分析？\n' + describeScope(turn.scope))) return;
  busy.value = true;
  error.value = '';
  try {
    const result = await submit({ intent, parentMessageId: turn.outputMessageId });
    if (!fileChat.value) return refresh();
    const draft = question.value;
    turns.value.push({
      ...result, text: turn.text, parentMessageId: turn.parentMessageId, scope: turn.scope,
      state: 'Running', segments: [], sequence: '0',
    });
    selectBranch(turns.value.at(-1));
    question.value = draft;
    watchTurn();
  } catch (reason) {
    if (fileChat.value && (!(reason instanceof HttpError) || reason.status !== 409)) return reselect();
    fail(reason);
    if (intent === 'regenerate' && reason instanceof HttpError && reason.status === 403) {
      error.value = '无法确认原依据的访问权限，请重新选择获准资料后重新分析。';
    }
  }
}

async function send() {
  const text = question.value.trim();
  if (!text || emptyScope.value || !canAsk.value || busy.value || blocked.value) return;
  busy.value = true;
  error.value = '';
  try {
    if (fileChat.value) {
      if (!conversationId.value || !pinned.value) return reselect();
    } else await ensureConversation();
    const parentMessageId = editing.value ? editing.value.parentMessageId :
      visible.value.findLast(turn => turn.state === 'Completed')?.outputMessageId;
    const data = {
      text, parentMessageId, editMessageId: editing.value?.inputMessageId,
      ...(!fileChat.value && {
        model: model.value,
        skill: !pinned.value && scope.value.mode === 'auto' && skill.value || undefined,
      }),
      intent: 'ask', scope: pinned.value ?? scope.value,
    };
    const ref = await submit(data);
    turns.value.push({
      ...ref, text, parentMessageId, model: data.model, scope: data.scope,
      state: 'Running', segments: [], sequence: '0',
    });
    selectBranch(turns.value.at(-1));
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

// Browser back/forward cache can restore an entire document without a new HTTP request.
function cachedPage(event: PageTransitionEvent) {
  if (!event.persisted || !fileChat.value) return;
  if (event.type === 'pagehide') reselect();
  else location.reload();
}

onMounted(() => {
  window.addEventListener('pagehide', cachedPage);
  window.addEventListener('pageshow', cachedPage);
  void load();
});
onUnmounted(() => {
  closeStream?.();
  window.removeEventListener('pagehide', cachedPage);
  window.removeEventListener('pageshow', cachedPage);
});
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
      <a v-if="attachment" class="new" href="/">返回首页</a>
      <button v-else-if="!attachmentOnly" class="new" :disabled="busy || !assistant" @click="newChat">＋ 新建会话</button>
      <ConversationLibrary v-if="demo || (!blocked && fileChat && fileActions.includes('FileQa.Search'))"
        :file-chat="fileChat" :current="conversationId" @removed="newChat" />
      <section v-if="!fileChat && !attachment && !attachmentOnly">
        <label>选择助手
          <select v-model="assistantId" :disabled="!!conversationId || busy" @change="skill = ''; model = 'auto'; scope = { mode: 'auto' }">
            <option v-for="item in assistants" :key="item.assistantId" :value="item.assistantId">{{ item.name }}</option>
          </select>
        </label>
        <label>模型模式
          <select v-model="model" :disabled="busy">
            <option v-for="choice in assistant?.models" :key="label(choice)" :value="choice">{{ label(choice) }}</option>
          </select>
        </label>
        <label v-if="!blocked && !launchFiles && scope.mode === 'auto' && assistant?.skills?.length">本轮技能
          <select v-model="skill" :disabled="busy">
            <option value="">不指定</option>
            <option v-for="item in assistant.skills" :key="item.name" :value="item.name">
              {{ item.name }} · v{{ item.version }} · {{ item.description }}
            </option>
          </select>
        </label>
        <label class="temp">
          <input v-model="temporary" type="checkbox" :disabled="!!conversationId || busy">临时会话
        </label>
        <label v-if="demo && !blocked && !launchFiles" class="scope">合成资料范围
          <select v-model="scopeChoice" :disabled="busy" @change="skill = ''">
            <option :value="{ mode: 'auto' }">自动</option>
            <option v-if="bases.length" value="all">全局（获准知识库）</option>
            <option v-if="bases.length" value="custom">指定知识库</option>
            <option v-for="item in selections" :key="item.label" :value="item.scope">{{ item.label }}</option>
          </select>
        </label>
        <div v-if="!blocked && !launchFiles && scope.mode === 'knowledgeBases'" role="group"
          aria-label="获准知识库" class="bases">
          <label v-for="base in bases" :key="base.id">
            <input v-model="selectedBases" type="checkbox" :value="base.id" :disabled="busy">{{ base.name }}
          </label>
          <small v-if="emptyScope">请至少选择一个知识库。</small>
        </div>
        <PersonalMemory v-if="!blocked && !temporary && assistant?.personalMemory"
          :assistant="assistant.name" :busy="busy" :ensure-conversation="ensureConversation" />
        <p>临时会话不读写长期记忆。</p>
      </section>
      <footer v-if="username">
        <b>{{ username[0] }}</b>{{ username }}
        <button @click="logout">退出</button>
      </footer>
    </aside>
    <main>
      <header>
        {{ attachment || attachmentOnly ? '私有附件' : temporary ? '临时会话' : fileChat ? '文件问答' : '个人会话' }}
        <select v-if="leaves.length > 1" aria-label="会话分支" :value="selected" :disabled="busy"
          @change="switchBranch(leaves[($event.target as HTMLSelectElement).selectedIndex])">
          <option v-for="(leaf, index) in leaves" :key="leaf.runId" :value="leaf.runId">
            分支 {{ index + 1 }} · {{ leaf.text.slice(0, 18) }}
          </option>
        </select>
        <small v-else>仅自己可见</small>
        <TaskList v-if="demo || (fileChat && !blocked && fileActions.includes('FileQa.Tasks'))" :state="current?.state"
          :file-chat="fileChat" :can-ack="fileActions.includes('FileQa.Ack')" />
        <button aria-label="切换主题" @click="dark = !dark">{{ dark ? '☀' : '☾' }}</button>
      </header>
      <AttachmentChat v-if="attachment" :id="attachment" />
      <template v-else>
      <div v-if="attachmentOnly" class="welcome">
        <h1>用一份私有附件提问</h1>
        <p>选择、拖放或粘贴合成 TXT，最大 1 MiB。</p>
        <small>附件仅本人可见，提交 24 小时后到期。</small>
      </div>
      <div v-else ref="feed" class="feed">
        <article v-if="turns.length">
          <div v-for="turn in visible" :key="turn.runId" :id="'message-' + turn.runId" tabindex="-1">
            <div class="question">{{ turn.text }}</div>
            <small v-for="(text, i) in turn.additions" :key="i" class="addition">补充 · {{ text }}</small>
            <div v-if="demo || (fileChat && canAsk)" class="actions"><button :disabled="busy" @click="edit(turn)">编辑提问</button></div>
            <strong v-if="fileChat">文件问答</strong>
            <strong v-else>{{ assistant?.name }}<small v-if="turn.model">{{ label(turn.model) }}</small>
              <small v-for="used in turn.skills" :key="used.name">{{ used.name }} · v{{ used.version }}</small></strong>
            <div class="reply" :class="{ running: turn.state === 'Running' }">
              <span v-for="(segment, index) in turn.segments" :key="index" data-segment :class="{ claim: segment.kind }">
                <small v-if="segment.kind">{{ kinds[segment.kind] }} · </small>{{ segment.text }}<template v-if="fileChat">
                  <template v-if="turn.state === 'Completed' && launchFiles && fileActions.includes('FileQa.Evidence')">
                    <template v-if="launchFiles.length > 1">
                      <small v-for="citation in segment.citations" :key="citation.evidenceId">[{{ citation.number }}]</small>
                    </template>
                    <template v-if="segment.kind !== 'inference'">
                      <FileLocation v-for="id in segment.evidenceIds" :key="id" :run-id="turn.runId"
                        :can-download="fileActions.includes('FileQa.Download')"
                        :can-preview="fileActions.includes('FileQa.Preview')" :answer="segment.text" :evidence-id="id" :files="launchFiles" @denied="reselect" />
                    </template>
                  </template>
                </template>
                <template v-else>
                  <CitationButton v-for="citation in segment.citations" :key="citation.evidenceId"
                    :run-id="turn.runId" :citation="citation" />
                </template>
              </span>
            </div>
            <template v-if="turn.state === 'Completed' && turn.outputMessageId">
              <div v-if="demo || fileActions.includes('FileQa.Regenerate') || fileActions.includes('FileQa.Reanalyze')" class="actions">
                <button v-if="demo || fileActions.includes('FileQa.Regenerate')" :disabled="busy || !!editing"
                  @click="derive(turn, 'regenerate')">重新生成</button>
                <button v-if="demo || fileActions.includes('FileQa.Reanalyze')" :disabled="busy || !!editing"
                  @click="derive(turn, 'reanalyze')">重新分析</button>
              </div>
              <AnswerFeedback v-if="demo" :run-id="turn.runId" @denied="commandError" />
            </template>
            <small v-if="progress(turn)" role="status">{{ progress(turn) }}</small>
            <small v-if="turn.state === 'Cancelled'">任务已停止</small>
          </div>
        </article>
        <div v-else-if="fileChat && !blocked && !busy" class="welcome">
          <h1>已确认所选资料</h1>
          <p>{{ canAsk ? '请根据下方选定的版本提问。' : '此会话仅使用下方版本，提问功能尚未开放。' }}</p>
        </div>
        <div v-else-if="!blocked && !fileChat" class="welcome">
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
        <div v-if="launchFiles" class="selection" role="region" aria-label="仅选中资料">
          <strong>仅选中资料</strong>
          <template v-for="file in launchFiles" :key="file.fileId + file.versionId">
            <span>{{ file.title }} · {{ file.version ? 'V' + file.version : file.versionId }}</span>
            <button v-if="fileChat && !blocked && fileActions.includes('FileQa.Latest')" type="button"
              :disabled="openingLatest" :aria-label="'另询最新版本 ' + file.title" @click="openLatest(file.fileId)">另询最新版本</button>
            <button v-else-if="demo && bases.length && !blocked" type="button" :disabled="busy"
              :aria-label="'另询' + file.title + '最新版'" @click="askLatest(file)">新会话询问最新版</button>
          </template>
        </div>
        <div v-if="scope.mode === 'knowledgeBases' && scope.latestFileId" class="selection">
          <strong>仅查询 {{ scope.latestFileId }} 最新版</strong>
          <button type="button" :disabled="busy" @click="scope = { mode: 'auto' }">取消最新版选择</button>
        </div>
        <RunControls v-if="!blocked && conversationId && (demo || canSteerFile || (fileChat && waiting && fileActions.includes('FileQa.Cancel')))"
          :key="conversationId" :file-chat="fileChat" :file-actions="fileActions" :run-id="activeId" :waiting="waiting" :text="question"
          @sent="commandSent" @failed="commandError" />
        <div v-if="editing" class="actions">编辑后将新建分支
          <button type="button" :disabled="busy" @click="selectBranch(visible.at(-1))">取消编辑</button>
        </div>
        <div v-if="!attachmentOnly && !blocked && (!fileChat || canAsk || canSteerFile)" class="composer">
          <textarea ref="input" v-model="question" aria-label="输入问题" placeholder="输入问题，Shift + Enter 换行"
            rows="2" maxlength="8000" @keydown.enter.exact="!$event.isComposing && ($event.preventDefault(), send())"></textarea>
          <button v-if="!activeId" type="submit" aria-label="发送" :disabled="busy || emptyScope || !canAsk || !question.trim()">↑</button>
        </div>
        <p>合成模型演示 · 请勿输入真实资料 · <PrivateAttachments :upload="canUpload && !blocked && !conversationId ? upload : undefined" /></p>
      </form>
      </template>
    </main>
  </div>
</template>
