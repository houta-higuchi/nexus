<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue';
import { Button as VanButton } from 'vant';
import 'vant/es/button/style';
import { useViewport } from './stores/viewport';
import { useReadingPosition } from './composables/readingPosition';
import { preference, remember, themes } from './composables/preferences';
import SourcePicker from './views/mobile/SourcePicker.vue';
import MobileNavigation from './views/mobile/Navigation.vue';
import AttachmentChat from './AttachmentChat.vue';
import PrivateAttachments from './PrivateAttachments.vue';
import PersonalMemory from './PersonalMemory.vue';
import AnswerFeedback from './AnswerFeedback.vue';
import ConversationLibrary from './ConversationLibrary.vue';
import TaskList from './TaskList.vue';
import FileLocation from './FileLocation.vue';
import AnswerBody from './components/AnswerBody.vue';
import RunProgress from './RunProgress.vue';
import RunControls from './RunControls.vue';
import { useBranches } from './branches';
import { HttpError, isAccessDenied, observe, readFileConversation, request, type RunSnapshot, signOut, type Assistant, type Conversation, type LaunchFile, type Model, type Scope, type Turn } from './api';

const viewport = useViewport();
const initializing = ref(true);
const suspended = ref(false);
const ending = ref(false);
const logoutError = ref('');
const feedbackDenied = ref('');
const sessions = typeof BroadcastChannel === 'undefined' ? undefined : new BroadcastChannel('nexus.assistant.session');
let userId = '';
const username = ref('');
const demo = ref(false);
const attachment = ref('');
const canUpload = ref(false);
const attachmentOnly = ref(false);

async function upload(file: File) {
  if (file.size < 1 || file.size > 1048576 || file.name.length > 128 || file.name.trim() !== file.name ||
      !/\.txt$/i.test(file.name) || file.name.startsWith('.') || /[\p{Cc}\p{Cf}\\/:*?"<>|]/u.test(file.name)) throw Error();
  const data = new Uint8Array(await file.arrayBuffer());
  const text = new TextDecoder('utf-8', { fatal: true }).decode(data);
  if (!text || text.includes('\0')) throw Error();
  let binary = '';
  for (let i = 0; i < data.length; i += 8192) binary += String.fromCharCode(...data.subarray(i, i + 8192));
  if (!allowUpload.value) return;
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
// 用户先选资料、模型或技能再打字时，跨端刷新也要保留这次选择。分支继承的设置不算草稿。
const changedOptions = ref(false);
const invalidModel = computed(() => !assistant.value?.models.some(item =>
  typeof item === 'object' && typeof model.value === 'object' ? item.model === model.value.model : item === model.value));
const invalidSkill = computed(() => scope.value.mode === 'auto' && !!skill.value &&
  !assistant.value?.skills?.some(item => item.name === skill.value));
const bases = computed(() => assistant.value?.knowledgeBases ?? []);
const selectedBases = computed({
  get() {
    const ids = scope.value.mode === 'knowledgeBases' ? scope.value.knowledgeBaseIds : [];
    // 一项撤权就作废整次选择，不能把其余库当成用户确认的范围。
    return ids.every(id => bases.value.some(base => base.id === id)) ? ids : [];
  },
  set: (ids: string[]) => {
    changedOptions.value = true;
    const latestFileId = scope.value.mode === 'knowledgeBases' ? scope.value.latestFileId : undefined;
    scope.value = { mode: 'knowledgeBases', knowledgeBaseIds: ids, latestFileId };
  },
});
const emptyScope = computed(() => scope.value.mode === 'knowledgeBases' && !selectedBases.value.length);
const selectedNames = computed(() => bases.value.filter(base => selectedBases.value.includes(base.id)).map(base => base.name));
const scopeChoice = computed<Scope | 'all' | 'custom'>({
  get() {
    if (scope.value.mode !== 'knowledgeBases') return scope.value;
    return bases.value.length && selectedBases.value.length === bases.value.length ? 'all' : 'custom';
  },
  set(choice) {
    changedOptions.value = true;
    if (choice === 'all') selectedBases.value = bases.value.map(item => item.id);
    else if (choice === 'custom') selectedBases.value = [];
    else scope.value = choice;
  },
});
const launchFiles = ref<LaunchFile[]>();
const blocked = ref(false);
const fileChat = ref(false);
const specialSite = computed(() => fileChat.value || !!attachment.value || attachmentOnly.value);
const mobileChat = computed(() => viewport.mobile && !specialSite.value);
const allowUpload = computed(() => canUpload.value && !blocked.value && !conversationId.value &&
  !initializing.value && !ending.value && !suspended.value && !mobileChat.value);
const kinds = { fact: '事实', inference: '推断', gap: '缺证' };
const api = computed(() => fileChat.value ? '/api/ai/file-qa' : '/api/ai');
const fileActions = ref<string[]>([]);
const canAsk = computed(() => fileChat.value ? fileActions.value.includes('FileQa.Ask') : !!assistant.value);
const pinned = computed<Scope | undefined>(() => launchFiles.value && ({
  mode: 'selectedOnly',
  files: launchFiles.value.map(({ fileId, versionId }) => ({ fileId, versionId })),
}));
const selections: { label: string; scope: Scope }[] = [['A'], ['B'], ['A', 'B']].map(ids => ({
  label: '仅 ' + ids.join('、'),
  scope: { mode: 'selectedOnly', files: ids.map(fileId => ({ fileId, versionId: 'v1' })) },
}));
selections.push({
  label: '仅合成设备手册 V3',
  scope: { mode: 'selectedOnly', files: [{ fileId: 'sample-manual', versionId: 'v3' }] },
});
const sourceOptions = computed(() => selections.map(({ scope }) => ({ scope, label: describeScope(scope) })));
const temporary = ref(false);
const conversationId = ref('');
const turns = ref<Turn[]>([]);
const { selected, editing, leaves, visible, branchFor, locate, select } = useBranches(turns, conversationId, fileChat);
const current = computed(() => fileChat.value ? visible.value.at(-1) : turns.value.at(-1));
const waiting = computed(() => current.value?.state === 'WaitingForTask' || current.value?.state === 'WaitingForUser');
const canSteerFile = computed(() => fileChat.value && waiting.value && fileActions.value.includes('FileQa.Steer'));
const activeId = computed(() => current.value?.state === 'Running' || waiting.value ? current.value?.runId : undefined);
const activeElsewhere = computed(() => !!activeId.value && visible.value.at(-1)?.runId !== activeId.value);
const question = ref('');
const hasDraft = computed(() => !!question.value || !!editing.value || changedOptions.value);
const connection = ref('');
const busy = ref(true);
const error = ref('');
const canSend = computed(() => !!question.value.trim() && !busy.value && !blocked.value && canAsk.value &&
  (fileChat.value || (!emptyScope.value && !invalidModel.value && !invalidSkill.value)));
const { readFrom, rememberPosition, restorePosition, following } = useReadingPosition();
const input = ref<HTMLTextAreaElement>();
const drawer = ref(false);
const scheme = matchMedia('(prefers-color-scheme: dark)');
const systemDark = ref(scheme.matches);
const theme = ref(themes.find(name => name === preference('theme')) ?? '跟随系统');
const dark = computed(() => theme.value === '跟随系统' ? systemDark.value : theme.value === '深色');
const updateScheme = () => { systemDark.value = scheme.matches; };
watch(theme, name => remember('theme', name));
watch(() => viewport.mobile, () => { drawer.value = false; });
const suggestions = ['准备一次项目会议', '制定本周工作计划', '写一份汇报提纲'];
let closeStream: (() => void) | undefined;
let creating = crypto.randomUUID();
let pending: { key: string; id: string } | undefined;

function label(choice: Model) {
  return typeof choice === 'object' ? choice.model : { auto: '自动', fast: '快速', deep: '深度' }[choice];
}

function validLaunch(files?: LaunchFile[], original?: LaunchFile[]) {
  return demo.value && Array.isArray(files) && files.length > 0 &&
    (!original || original.length === files.length) &&
    files.every((file, index) => file?.title && file.fileId && file.versionId &&
      (!original || file.fileId === original[index].fileId && file.versionId === original[index].versionId));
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

function sourceUnavailable(reason: unknown) {
  return (launchFiles.value || scope.value.mode !== 'auto') && reason instanceof HttpError &&
    (reason.status === 400 || isAccessDenied(reason) || reason.status >= 500);
}

function fail(reason: unknown) {
  if (fileChat.value && (!(reason instanceof HttpError) || reason.status !== 409) || sourceUnavailable(reason)) {
    const launched = !!launchFiles.value;
    reselect(reason);
    question.value = '';
    scope.value = { mode: 'auto' };
    if (!launched && !fileChat.value) error.value = '无法确认当前资料范围，请刷新后重新选择获准资料。';
    return;
  }
  if (isAccessDenied(reason)) turns.value = [];
  error.value = reason instanceof HttpError ? reason.message : '连接中断，请刷新页面查看最新进度。';
  busy.value = false;
}

function sync() {
  const turn = current.value;
  busy.value = !!activeId.value;
  void nextTick(restorePosition);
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
  if (isAccessDenied(reason)) {
    closeStream?.();
    fail(reason);
    return;
  }
  error.value = reason instanceof HttpError ? reason.message : '无法确认命令是否受理，请重试。';
}

function historyDenied(reason: HttpError) {
  if (reason.status === 401) {
    leave();
    location.replace('/');
  } else if (conversationId.value) {
    blocked.value = true;
    editing.value = undefined;
    question.value = '';
    scope.value = { mode: 'auto' };
    commandError(reason);
  }
}

function refresh(delay = 0) {
  closeStream?.();
  if (ending.value) return;
  if (document.hidden && suspended.value) return;
  busy.value = true;
  const id = conversationId.value;
  let closed = false;
  const timer = setTimeout(async () => {
    let readingConversation = false;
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
      if (suspended.value) {
        const user = await request<{ userId: string; demo?: boolean }>('/bff/user');
        if (closed) return;
        if (!user.userId || user.userId !== userId || (user.demo === true) !== demo.value) return location.replace('/');
        const allowed = await request<Assistant[]>('/api/ai/assistants');
        if (closed) return;
        assistants.value = allowed;
        if (!assistant.value) return location.replace('/');
        if (!id) {
          suspended.value = false;
          busy.value = false;
          connection.value = '';
          return;
        }
      }
      readingConversation = true;
      const view = await request<Conversation>('/api/ai/conversations/' + encodeURIComponent(id));
      if (closed) return;
      if (suspended.value && (view.assistantId !== assistantId.value || view.conversationId !== id)) return location.replace('/');
      suspended.value = false;
      connection.value = '';
      if (launchFiles.value || view.launchFiles !== undefined) {
        if (!launchFiles.value || !validLaunch(view.launchFiles, launchFiles.value)) return reselect();
        launchFiles.value = view.launchFiles;
      }
      const previous = current.value?.runId;
      const draftPath = hasDraft.value ? visible.value : undefined;
      turns.value = view.turns;
      if (draftPath) {
        const path = visible.value;
        if (path.length !== draftPath.length || draftPath.some((turn, index) =>
          path[index].runId !== turn.runId || path[index].inputMessageId !== turn.inputMessageId ||
          path[index].parentMessageId !== turn.parentMessageId)) {
          reselect();
          error.value = '草稿对应的消息已不可用，请重新选择会话。';
          return;
        }
        if (editing.value) editing.value = path.find(turn => turn.runId === editing.value?.runId);
      } else if (current.value && current.value.runId !== previous) {
        if (following()) selectBranch(current.value);
        else {
          // 阅读旧消息时仍显示同一分支的新追问，不跳到末尾或其他分支。
          const descendant = branchFor(selected.value);
          if (descendant) selected.value = descendant.runId;
        }
      }
      if (view.rejected) error.value = '此会话有 ' + view.rejected + ' 条排队追问未能启动。';
      watchTurn(view.queued);
    } catch (reason) {
      if (closed) return;
      if (fileChat.value) return reselect(reason);
      if (readingConversation && sourceUnavailable(reason)) {
        suspended.value = false;
        connection.value = '';
        return fail(reason);
      }
      if (isAccessDenied(reason)) {
        if (suspended.value) return location.replace('/');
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

function visibilityChanged() {
  if (ending.value) return;
  if (document.hidden) {
    drawer.value = false;
    closeStream?.();
    suspended.value = true;
  } else if (suspended.value) {
    if (specialSite.value || !userId || blocked.value || (busy.value && !activeId.value)) return location.reload();
    refresh();
  }
}

function watchTurn(queued = 0) {
  if (document.hidden && activeId.value) return visibilityChanged();
  if (suspended.value) return;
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
      if (isAccessDenied(reason)) commandError(reason);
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

function selectBranch(turn?: Turn, anchor?: string) {
  select(turn, anchor);
  changedOptions.value = false;
  question.value = '';
  error.value = '';
  scope.value = pinned.value ?? turn?.scope ?? { mode: 'auto' };
  skill.value = '';
  model.value = turn?.model ?? 'auto';
  readFrom(anchor);
}

function returnToActive() {
  if (!activeElsewhere.value) return;
  if (hasDraft.value && !window.confirm('放弃当前草稿并回到运行分支？')) return;
  selectBranch(current.value);
}

function edit(turn: Turn) {
  editing.value = turn;
  question.value = turn.text;
  model.value = turn.model ?? 'auto';
  scope.value = turn.scope;
  input.value?.focus();
}

function newChat() {
  drawer.value = false;
  connection.value = '';
  skill.value = '';
  launchFiles.value = undefined;
  blocked.value = false;
  conversationId.value = '';
  select();
  changedOptions.value = false;
  scope.value = { mode: 'auto' };
  closeStream?.();
  creating = crypto.randomUUID();
  pending = undefined;
  turns.value = [];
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

// 删除回执可能晚于抽屉关闭。仅清掉仍在显示的同一会话。
function clearDeleted(id: string) {
  if (!ending.value && !suspended.value && conversationId.value === id) newChat();
}

function chooseAssistant(id: string) {
  if (assistantId.value === id || (busy.value && !activeId.value)) return;
  if (!assistants.value.some(item => item.assistantId === id)) return;
  if (conversationId.value || blocked.value) newChat();
  changedOptions.value = false;
  assistantId.value = id;
  remember('choice.' + userId, id);
  error.value = '';
  skill.value = '';
  scope.value = { mode: 'auto' };
  model.value = 'auto';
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
    const user = await request<{ userId?: string; username: string; demo?: boolean; permissions?: string[] }>('/bff/user');
    username.value = user.username;
    const isDemo = user.demo === true;
    if (!isDemo && (opening || params.has('fileConversation'))) {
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
    if (!isDemo && params.has('attachment')) {
      const id = params.get('attachment')!;
      if (params.size !== 1 || location.hash || !/^[a-f0-9-]{36}$/.test(id)) return reselect();
      attachment.value = id;
      return;
    }
    canUpload.value = !isDemo && !params.size && Array.isArray(user.permissions) &&
      user.permissions.includes('Attachment.Upload');
    try {
      assistants.value = await request('/api/ai/assistants');
    } catch (reason) {
      if (canUpload.value && reason instanceof HttpError && [403, 404].includes(reason.status)) {
        attachmentOnly.value = true;
        busy.value = false;
        return;
      }
      throw reason;
    }
    if (!user.userId) throw new HttpError(403);
    userId = user.userId;
    demo.value = isDemo;
    assistantId.value = assistants.value[0]?.assistantId ?? '';
    let id = params.get('conversation');
    if (!id && !opening) {
      const previous = preference('choice.' + userId);
      if (previous) assistantId.value = previous;
      if (!assistant.value) {
        assistantId.value = '';
        error.value = assistants.value.length ? '上次使用的助手已不可用，请重新选择助手。' : '暂无可用助手，无法发送问题。';
      }
    }
    if (opening) {
      if (!demo.value) return reselect();
      const created = await request<{ conversationId: string }>('/api/ai/conversations', {
        requestId: creating, assistantId: assistantId.value, launchId,
      });
      id = created.conversationId;
      if (!id) return reselect();
    }
    if (id) {
      const view = await request<Conversation>('/api/ai/conversations/' + encodeURIComponent(id));
      if (opening || view.launchFiles !== undefined) {
        if (!validLaunch(view.launchFiles)) return reselect();
        launchFiles.value = view.launchFiles;
      }
      conversationId.value = view.conversationId;
      assistantId.value = view.assistantId;
      if (!assistant.value) throw new HttpError(403);
      temporary.value = view.temporary;
      turns.value = view.turns;
      const branch = params.get('branch');
      const target = branchFor(branch);
      if (branch !== null && !target) throw new HttpError(404);
      selectBranch(target ?? (activeId.value ? current.value : leaves.value.at(-1)), branch ?? undefined);
      if (view.rejected) error.value = '此会话有 ' + view.rejected + ' 条排队追问未能启动。';
      watchTurn(view.queued);
      if (branch && target) {
        await nextTick();
        const message = document.getElementById('message-' + branch);
        message?.focus({ preventScroll: true });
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
    await locate();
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

function evidenceUnavailable() {
  reselect();
  question.value = '';
  scope.value = { mode: 'auto' };
  error.value = '暂时无法核验原依据，请刷新会话或重新选择获准资料后重新分析。';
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
    if (!fileChat.value) {
      changedOptions.value = false;
      readFrom();
      return refresh();
    }
    const draft = question.value;
    turns.value.push({
      ...result, text: turn.text, parentMessageId: turn.parentMessageId, scope: turn.scope,
      state: 'Running', segments: [], sequence: '0',
    });
    selectBranch(turns.value.at(-1));
    question.value = draft;
    watchTurn();
  } catch (reason) {
    if (fileChat.value) return fail(reason);
    if (reason instanceof HttpError && (isAccessDenied(reason) || reason.status >= 500)) {
      evidenceUnavailable();
    } else fail(reason);
  }
}

function enter(event: KeyboardEvent) {
  // 独立文件站点保留桌面键盘快捷键，窗口缩窄时也可回车发送。
  if (event.isComposing || event.keyCode === 229 || matchMedia('(pointer: coarse)').matches) return;
  if (viewport.mobile && (!fileChat.value || navigator.maxTouchPoints > 0)) return;
  event.preventDefault();
  void send();
}

async function send() {
  const text = question.value.trim();
  if (!canSend.value) return;
  busy.value = true;
  error.value = '';
  try {
    if (fileChat.value) {
      if (!conversationId.value || !pinned.value) return reselect();
    } else await ensureConversation();
    if (ending.value || suspended.value) return;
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
    if (ending.value || blocked.value) return;
    if (!fileChat.value) remember('choice.' + userId, assistantId.value);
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

function leave() {
  ending.value = true;
  closeStream?.();
  turns.value = [];
  question.value = '';
  launchFiles.value = undefined;
  editing.value = undefined;
  demo.value = false;
  assistants.value = [];
  username.value = '';
  pending = undefined;
}

function denyFeedback(reason: HttpError) {
  leave();
  feedbackDenied.value = reason.message;
}

async function logout() {
  leave();
  logoutError.value = '';
  try {
    await signOut();
    sessions?.postMessage('logout');
    location.replace('/');
  } catch {
    logoutError.value = '无法确认退出结果，请重试。';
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
  if (sessions) sessions.onmessage = event => {
    if (event.data === 'logout') {
      leave();
      location.replace('/');
    }
  };
  scheme.addEventListener('change', updateScheme);
  document.addEventListener('visibilitychange', visibilityChanged);
  void load().finally(() => { initializing.value = false; });
});
onUnmounted(() => {
  window.removeEventListener('pagehide', cachedPage);
  window.removeEventListener('pageshow', cachedPage);
  sessions?.close();
  scheme.removeEventListener('change', updateScheme);
  document.removeEventListener('visibilitychange', visibilityChanged);
  closeStream?.();
});
</script>

<template>
  <p v-if="feedbackDenied" role="alert">{{ feedbackDenied }} <a href="">刷新</a></p>
  <p v-else-if="ending" role="status">
    {{ logoutError || '正在退出登录…' }}
    <button v-if="logoutError" @click="logout">重试</button>
  </p>
  <p v-else-if="suspended" role="status">{{ connection || '正在重新核对会话…' }}</p>
  <div v-else class="workspace" :class="{ dark, special: specialSite }" :style="viewport.style">
    <component :is="mobileChat ? MobileNavigation : 'aside'"
      v-bind="mobileChat ? { assistant, assistants, disabled: busy && !activeId, modelValue: drawer,
        'onUpdate:modelValue': (value: boolean) => drawer = value, onChoose: chooseAssistant, onCreate: newChat } : {}">
      <div class="brand">
        <svg width="30" height="30" viewBox="0 0 32 32" aria-hidden="true">
          <path fill="currentColor" d="M2 10 16 2l14 8-14 8zM2 14l14 8 14-8v7l-14 8L2 21z"/>
        </svg>
        Nexus <small>AI 助手</small>
      </div>
      <a v-if="attachment" class="new" href="/">返回首页</a>
      <button v-else-if="!attachmentOnly && !fileChat" class="new" :disabled="(busy && !activeId) || !assistant" @click="newChat">＋ 新建会话</button>
      <TaskList v-if="viewport.mobile && demo" :state="current?.state" />
      <ConversationLibrary v-if="(demo && (!viewport.mobile || drawer)) || (!blocked && fileChat && fileActions.includes('FileQa.Search'))"
        :file-chat="fileChat" :inline="viewport.mobile && !fileChat"
        :current="conversationId" :clear-deleted="clearDeleted" @denied="historyDenied" />
      <section v-if="!specialSite" :aria-label="viewport.mobile ? '个人设置' : undefined">
        <template v-if="viewport.mobile">
          <b>个人设置</b>
          <div class="themes" role="group" aria-label="主题">
            <button v-for="name in themes" :key="name" :aria-pressed="theme === name" @click="theme = name">{{ name }}</button>
          </div>
        </template>
        <label v-if="!viewport.mobile">选择助手
          <select :value="assistantId" :disabled="!!conversationId || busy" @change="chooseAssistant(($event.target as HTMLSelectElement).value)">
            <option v-if="!busy && !assistant" value="" disabled>请选择助手</option>
            <option v-for="item in assistants" :key="item.assistantId" :value="item.assistantId">{{ item.name }}</option>
          </select>
        </label>
        <label>模型模式
          <select v-model="model" :disabled="busy" @change="changedOptions = true">
            <option v-if="invalidModel" disabled :value="model">请重新选择模型</option>
            <option v-for="choice in assistant?.models" :key="label(choice)" :value="choice">{{ label(choice) }}</option>
          </select>
        </label>
        <label v-if="!blocked && !launchFiles && scope.mode === 'auto' && (assistant?.skills?.length || invalidSkill)">本轮技能
          <select v-model="skill" :disabled="busy" @change="changedOptions = true">
            <option v-if="invalidSkill" disabled :value="skill">请重新选择技能</option>
            <option value="">不指定</option>
            <option v-for="item in assistant?.skills" :key="item.name" :value="item.name">
              {{ item.name }} · v{{ item.version }} · {{ item.description }}
            </option>
          </select>
        </label>
        <label class="temp">
          <input v-model="temporary" type="checkbox" :disabled="!!conversationId || busy">临时会话
        </label>
        <label v-if="!viewport.mobile && demo && !blocked && !launchFiles" class="scope">合成资料范围
          <select v-model="scopeChoice" :disabled="busy" @change="skill = ''">
            <option :value="{ mode: 'auto' }">自动</option>
            <option v-if="bases.length" value="all">全局（获准知识库）</option>
            <option v-if="bases.length" value="custom">指定知识库</option>
            <option v-for="item in selections" :key="item.label" :value="item.scope">{{ item.label }}</option>
          </select>
        </label>
        <div v-if="!viewport.mobile && demo && !blocked && !launchFiles && scope.mode === 'knowledgeBases'" role="group"
          aria-label="获准知识库" class="bases">
          <label v-for="base in bases" :key="base.id">
            <input v-model="selectedBases" type="checkbox" :value="base.id" :disabled="busy">{{ base.name }}
          </label>
          <small v-if="emptyScope">请重新选择获准知识库。</small>
        </div>
        <PersonalMemory v-if="!blocked && !temporary && assistant?.personalMemory"
          :assistant="assistant.name" :busy="busy" :ensure-conversation="ensureConversation" />
        <p>临时会话不读写长期记忆。</p>
      </section>
      <footer v-if="username">
        <b>{{ username[0] }}</b>{{ username }}
        <button @click="logout">退出登录</button>
      </footer>
    </component>
    <main>
      <header v-if="specialSite || !viewport.mobile || leaves.length > 1">
        {{ attachment || attachmentOnly ? '私有附件' : temporary ? '临时会话' : fileChat ? '文件问答' : '个人会话' }}
        <select v-if="leaves.length > 1" aria-label="会话分支" :value="selected" :disabled="busy"
          @change="switchBranch(leaves[($event.target as HTMLSelectElement).selectedIndex])">
          <option v-for="(leaf, index) in leaves" :key="leaf.runId" :value="leaf.runId">
            分支 {{ index + 1 }} · {{ leaf.text.slice(0, 18) }}
          </option>
        </select>
        <small v-else>仅自己可见</small>
        <TaskList v-if="(demo && !viewport.mobile) || (fileChat && !blocked && fileActions.includes('FileQa.Tasks'))" :state="current?.state"
          :file-chat="fileChat" :can-ack="fileActions.includes('FileQa.Ack')" />
        <select v-if="!viewport.mobile" v-model="theme" aria-label="切换主题" class="theme">
          <option v-for="name in themes" :key="name">{{ name }}</option>
        </select>
      </header>
      <AttachmentChat v-if="attachment" :id="attachment" />
      <template v-else>
      <div v-if="attachmentOnly" class="welcome">
        <h1>用一份私有附件提问</h1>
        <p>选择、拖放或粘贴合成 TXT，最大 1 MiB。</p>
        <small>附件仅本人可见，提交 24 小时后到期。</small>
      </div>
      <div v-else ref="feed" class="feed" @scroll="rememberPosition">
        <article v-if="turns.length">
          <div v-for="turn in visible" :key="turn.runId" :id="'message-' + turn.runId" tabindex="-1">
            <div class="question">{{ turn.text }}</div>
            <small v-for="(text, i) in turn.additions" :key="i" class="addition">补充 · {{ text }}</small>
            <div v-if="demo || (fileChat && canAsk)" class="actions"><button :disabled="busy" @click="edit(turn)">编辑提问</button></div>
            <strong v-if="fileChat">文件问答</strong>
            <strong v-else class="author">
              <svg v-if="viewport.mobile" width="22" height="22" viewBox="0 0 32 32" aria-hidden="true">
                <path fill="currentColor" d="M2 10 16 2l14 8-14 8zM2 14l14 8 14-8v7l-14 8L2 21z"/>
              </svg>{{ assistant?.name }}<small v-if="turn.model">{{ label(turn.model) }}</small>
              <small v-for="used in turn.skills" :key="used.name">{{ used.name }} · v{{ used.version }}</small></strong>
            <div v-if="fileChat" class="reply" :class="{ running: turn.state === 'Running' }">
              <span v-for="(segment, index) in turn.segments" :key="index" data-segment :class="{ claim: segment.kind }">
                <small v-if="segment.kind">{{ kinds[segment.kind] }} · </small>{{ segment.text }}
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
              </span>
            </div>
            <AnswerBody v-else :turn="turn" @unavailable="evidenceUnavailable" />
            <template v-if="turn.state === 'Completed' && turn.outputMessageId">
              <div v-if="demo || fileActions.includes('FileQa.Regenerate') || fileActions.includes('FileQa.Reanalyze')" class="actions">
                <button v-if="demo || fileActions.includes('FileQa.Regenerate')" :disabled="busy || !!editing"
                  @click="derive(turn, 'regenerate')">重新生成</button>
                <button v-if="demo || fileActions.includes('FileQa.Reanalyze')" :disabled="busy || !!editing"
                  @click="derive(turn, 'reanalyze')">重新分析</button>
              </div>
              <AnswerFeedback v-if="demo" :run-id="turn.runId" @denied="denyFeedback" />
            </template>
            <RunProgress :turn="turn" />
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
          <div v-if="viewport.mobile" class="wordmark">Nexus AI</div>
          <h1>今天想聊点什么？</h1>
          <div class="suggestions">
            <button v-for="(text, index) in suggestions" :key="text" :disabled="initializing" @click="question = text; input?.focus()">
              <svg v-if="viewport.mobile" width="21" height="21" viewBox="0 0 24 24" aria-hidden="true">
                <path v-if="index === 0" d="M14 20v-1a5 5 0 0 0-5-5H7a5 5 0 0 0-5 5v1M12 8a4 4 0 1 1-8 0 4 4 0 1 1 8 0M16 4a4 4 0 0 1 0 8m1 2a5 5 0 0 1 5 5v1"/>
                <path v-else-if="index === 1" d="M6 5h12q3 0 3 3v10q0 3-3 3H6q-3 0-3-3V8q0-3 3-3ZM7 3v4M17 3v4M3 10h18M8 15l3 3 5-5"/>
                <path v-else d="M6 3h8l5 5v11q0 2-2 2H6q-2 0-2-2V5q0-2 2-2ZM13 3v6h6M8 13h7M8 17h4"/>
              </svg>
              {{ text }} <span aria-hidden="true">↗</span>
            </button>
          </div>
        </div>
      </div>
      <form @submit.prevent="send">
        <div v-if="error" role="alert">{{ error }} <a href="">刷新</a></div>
        <div v-if="!blocked && assistant && (invalidModel || invalidSkill)" role="alert">
          {{ invalidModel ? '原模型已不可用，请重新选择模型。' : '原技能已不可用，请重新选择技能或不指定。' }}
        </div>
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
          <button type="button" :disabled="busy" @click="scopeChoice = { mode: 'auto' }">取消最新版选择</button>
        </div>
        <button v-if="activeElsewhere" type="button" @click="returnToActive">回到运行分支</button>
        <RunControls v-else-if="!blocked && conversationId && (demo || canSteerFile || (fileChat && waiting && fileActions.includes('FileQa.Cancel')))"
          :key="conversationId" :file-chat="fileChat" :file-actions="fileActions" :run-id="activeId" :waiting="waiting" :text="question"
          @sent="commandSent" @failed="commandError" />
        <div v-if="editing" class="actions">编辑后将新建分支
          <button type="button" :disabled="busy" @click="selectBranch(visible.at(-1))">取消编辑</button>
        </div>
        <div v-if="viewport.mobile && demo && !blocked && !launchFiles && scope.mode !== 'auto'"
          class="selection" role="region" aria-label="当前资料范围">
          <span v-if="scope.mode === 'selectedOnly'">仅选中资料 · {{ describeScope(scope) }}</span>
          <span v-else-if="emptyScope">请重新选择获准知识库。</span>
          <span v-else>{{ scopeChoice === 'all' ? '全部获准知识库' : '指定知识库' }} · {{ selectedNames.join('、') }}</span>
        </div>
        <div v-if="!attachmentOnly && !blocked && (!fileChat || canAsk || canSteerFile)" class="composer">
          <SourcePicker v-if="viewport.mobile && demo && assistant && !busy && !launchFiles" v-model="scopeChoice"
            v-model:selected="selectedBases" :files="sourceOptions" :bases="bases" @update:model-value="skill = ''" />
          <textarea ref="input" v-model="question" :disabled="initializing" aria-label="输入问题" :placeholder="viewport.mobile ? '输入你的问题…' : '输入问题，Shift + Enter 换行'"
            rows="2" maxlength="8000" @keydown.enter.exact="enter"></textarea>
          <template v-if="!activeId">
            <VanButton v-if="viewport.mobile" round native-type="submit" aria-label="发送"
              :disabled="!canSend">
              <svg width="24" height="24" viewBox="0 0 24 24" fill="none" aria-hidden="true">
                <path d="M12 20V4m-7 7 7-7 7 7" stroke="currentColor" stroke-width="2.2" stroke-linejoin="round" stroke-linecap="round"/>
              </svg>
            </VanButton>
            <button v-else type="submit" aria-label="发送" :disabled="!canSend">↑</button>
          </template>
        </div>
        <p>合成模型演示 · 请勿输入真实资料 · <PrivateAttachments :upload="allowUpload ? upload : undefined" /></p>
      </form>
      </template>
    </main>
  </div>
</template>
