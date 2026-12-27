export type Model = 'auto' | 'fast' | 'deep' | { model: string };
type Skill = { name: string; version: number };
export type Assistant = { personalMemory?: boolean; skills?: (Skill & { description: string })[]; assistantId: string; name: string; models: Model[]; knowledgeBases?: { id: string; name: string }[] };
export type Scope = { mode: 'auto' } | {
  mode: 'knowledgeBases'; knowledgeBaseIds: string[]; latestFileId?: string;
} | {
  mode: 'selectedOnly'; files: { fileId: string; versionId: string }[];
};
export type Citation = { evidenceId: string; number: number };
export type FileEvidence = {
  evidenceId: string; title: string; source: { fileId: string; versionId: string };
  preview?: string;
  excerpt: string;
  locator: { kind: 'lines'; label: string; line: number; headings?: string[] } | {
    kind: 'section'; label: string; headings: string[]; paragraph: number; table?: number; row?: number; column?: number;
  } | {
    kind: 'slide'; label: string; page: number; objectId: number; objectName: string;
  } | {
    kind: 'page' | 'image'; label: string; page: number; method: 'ocr' | 'text';
    precision: 'page' | 'region'; rect?: [number, number, number, number];
  } | { kind: 'cells'; label: string; line: number; sheet?: string; range: string };
};
export type Evidence = FileEvidence | {
  evidenceId: string; title: string; source: { deviceId: string };
  locator: { kind: 'measurements'; label: string; from: string; to: string }; excerpt: string;
};
type Segment = {
  text: string; evidenceIds: string[];
  kind?: 'fact' | 'inference' | 'gap'; citations?: Citation[];
};
export type Turn = {
  skills?: Skill[];
  runId: string; inputMessageId: string; parentMessageId?: string; outputMessageId?: string;
  model?: Model; scope: Scope; text: string; state: Task['state']; stage?: Task['stage']; reason?: Task['reason']; retryable?: boolean; additions?: string[];
  sequence: string; segments: Segment[];
};
export type RunSnapshot = Pick<Turn, 'runId' | 'inputMessageId' | 'outputMessageId' | 'state' | 'sequence' | 'segments' | 'stage' | 'reason'>;
export type LaunchFile = { version?: number; fileId: string; versionId: string; title: string };
export type Conversation = { launchFiles?: LaunchFile[]; conversationId: string; assistantId: string; temporary: boolean; queued: number; rejected: number; turns: Turn[] };

export class HttpError extends Error {
  constructor(readonly status: number, readonly code?: string) {
    super(code === 'Recheck' ? '资料版本已变化，请重新查询。' : code === 'reanalyze' ? '原依据缺失或已失效，请重新分析。' : ({
      401: '登录已过期，请刷新页面重新登录。', 403: '没有访问权限。', 404: '会话不存在或不可访问。',
      409: '会话已更新，请刷新后继续。', 400: '请检查问题和模型选择。',
    } as Record<number, string>)[status] ?? '服务暂时不可用，请稍后重试。');
  }
}

async function checkResponse(response: Response) {
  if (!response.ok) {
    const error = response.status === 409 ? await response.json().catch(() => undefined) : undefined;
    throw new HttpError(response.status, error?.code);
  }
}

export function isAccessDenied(reason: unknown): reason is HttpError & { status: 401 | 403 | 404 } {
  return reason instanceof HttpError && [401, 403, 404].includes(reason.status);
}

async function call(path: string, body?: object | null) {
  const response = await fetch(path, body === null ? {
    method: 'DELETE', headers: { 'X-Nexus-CSRF': '1' },
  } : body && {
    method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  await checkResponse(response);
  return response;
}

export async function request<T>(path: string, body?: object): Promise<T> {
  return (await call(path, body)).json();
}

export async function readFileConversation(id: string) {
  const response = await call('/api/ai/file-qa/conversations/' + encodeURIComponent(id));
  const actions = response.headers.get('X-Nexus-Actions')?.split(',').map(action => action.trim()) ?? [];
  const view: {
    conversationId: string; assistantId: string; temporary: boolean; mode: 'selectedOnly';
    turns: (RunSnapshot & Pick<Turn, 'text' | 'scope' | 'parentMessageId'>)[];
    launchFiles: { fileId: string; versionId: string; version: number; fileName: string }[];
  } = await response.json();
  return { view, actions };
}

export async function manageConversation(id: string, patch?: { title?: string; archived?: boolean; pinned?: boolean }) {
  const path = '/api/ai/conversations/' + encodeURIComponent(id);
  if (patch) await call(path + '/changes', { requestId: crypto.randomUUID(), ...patch });
  else await call(path, null);
}

export async function markRead(id: string, fileChat = false) {
  if (fileChat) {
    const response = await fetch('/api/ai/file-qa/tasks/' + encodeURIComponent(id) + '/ack', {
      method: 'POST', headers: { 'X-Nexus-CSRF': '1' },
    });
    if (!response.ok) throw new HttpError(response.status);
    return;
  }
  await call('/api/ai/tasks/' + encodeURIComponent(id) + '/ack', {});
}

export async function signOut() {
  await call('/bff/logout', {});
}

// 浏览器原生 EventSource 无法在新订阅时指定快照水位。服务端每帧只发送一行 JSON。
export function observe(turn: Turn, changed: () => void, disconnected: (error?: unknown) => void,
  api: '/api/ai' | '/api/ai/file-qa' = '/api/ai') {
  const controller = new AbortController();
  async function listen() {
    const response = await fetch(api + '/runs/' + encodeURIComponent(turn.runId) + '/events', {
      signal: controller.signal,
      headers: { Accept: 'text/event-stream', 'Last-Event-ID': turn.sequence },
    });
    await checkResponse(response);
    if (!response.body) throw new HttpError(response.status);
    const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
    let pending = '';
    while (!controller.signal.aborted) {
      const { done, value } = await reader.read();
      if (done || controller.signal.aborted) return;
      const frames = (pending + value).split(/\r?\n\r?\n/);
      pending = frames.pop()!;
      for (const frame of frames) {
        const id = /^id: *(\d+)$/m.exec(frame)?.[1];
        const type = /^event: *(\w+)$/m.exec(frame)?.[1];
        const payload = /^data: *(.*)$/m.exec(frame)?.[1];
        if (type === 'resync') return;
        if (!id || !payload || Number(id) <= Number(turn.sequence)) continue;
        const data = JSON.parse(payload);
        turn.sequence = id;
        turn.state = data.state;
        if (data.segment) turn.segments.push(data.segment);
        if (type === 'terminal') turn.outputMessageId = data.outputMessageId;
        changed();
        if (type === 'terminal' || controller.signal.aborted) return;
      }
    }
  }
  function reconnect(reason?: unknown) {
    if (!controller.signal.aborted) disconnected(reason);
  }
  void listen().then(() => reconnect(), reconnect);
  return () => controller.abort();
}

const reasons = {
  unavailable: '服务暂不可用，请稍后重试',
  unsupported: '暂不支持此文件格式。纯扫描 PDF 无法分析，请选择有可靠文字层的版本或其他资料。',
  processing: '资料处理失败，请检查资料后重新提问',
  noMatch: '证据不足。所选资料中没有匹配的依据，请调整条件或补充相关条款、现场记录。',
  revoked: '无权继续读取',
  version: '资料版本已变化，请重新选择',
  budget: '额度不足，任务已停止',
};

export interface Task {
  runId: string;
  conversationId: string;
  text: string;
  result?: string;
  unread: boolean;
  state: 'Running' | 'WaitingForTask' | 'WaitingForUser' | 'Completed' | 'Cancelled' | 'Failed';
  stage?: 'parse' | 'index';
  reason?: keyof typeof reasons;
  retryable: boolean;
}

export function progress(task: Pick<Task, 'state' | 'stage' | 'reason'>) {
  if (task.reason) return reasons[task.reason];
  if (task.state === 'WaitingForUser') return '缺少参数，请输入条件并点击“立即补充”';
  if (task.state === 'WaitingForTask') {
    if (!task.stage) return '正在核对读取结果';
    return task.stage === 'index' ? '正在建立索引，可关闭页面' : '正在解析资料，可关闭页面';
  }
  return '';
}
