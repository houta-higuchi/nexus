export type Model = 'auto' | 'fast' | 'deep' | { model: string };
export type Assistant = { assistantId: string; name: string; models: Model[] };
export type Scope = { mode: 'auto' } | {
  mode: 'selectedOnly'; files: { fileId: string; versionId: string }[];
};
export type Turn = {
  runId: string; inputMessageId: string; parentMessageId?: string; outputMessageId?: string;
  model: Model; scope: Scope; text: string; state: 'Running' | 'Completed' | 'Failed';
  sequence: string; segments: { text: string; evidenceIds: string[] }[];
};
export type Conversation = { conversationId: string; assistantId: string; temporary: boolean; turns: Turn[] };

export class HttpError extends Error {
  constructor(readonly status: number) {
    super(({
      401: '登录已过期，请刷新页面重新登录。', 403: '没有访问权限。', 404: '会话不存在或不可访问。',
      409: '会话已更新，请刷新后继续。', 400: '请检查问题和模型选择。',
    } as Record<number, string>)[status] ?? '服务暂时不可用，请稍后重试。');
  }
}

async function call(path: string, body?: object) {
  const response = await fetch(path, body && {
    method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new HttpError(response.status);
  return response;
}

export async function request<T>(path: string, body?: object): Promise<T> {
  return (await call(path, body)).json();
}

export async function signOut() {
  await call('/bff/logout', {});
}

export function observe(turn: Turn, changed: () => void, disconnected: () => void) {
  const stream = new EventSource('/api/ai/runs/' + encodeURIComponent(turn.runId) + '/events');
  function accept(event: MessageEvent) {
    if (Number(event.lastEventId) <= Number(turn.sequence)) return;
    const data = JSON.parse(event.data);
    turn.sequence = event.lastEventId;
    turn.state = data.state;
    if (data.segment) turn.segments.push(data.segment);
    if (event.type === 'terminal') {
      turn.outputMessageId = data.outputMessageId;
      stream.close();
    }
    changed();
  }
  for (const type of ['answer', 'terminal', 'state']) stream.addEventListener(type, accept as EventListener);
  stream.onerror = () => {
    stream.close();
    disconnected();
  };
  return () => stream.close();
}
