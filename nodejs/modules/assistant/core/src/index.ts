import { randomUUID } from 'node:crypto';
import { Run, type Execute } from './run.js';
export type { Execute, Question, Frame } from './run.js';
import { isModelSelection, type ModelSelection } from '@nexus/model-contracts';

export interface Principal {
  sub: string;
  permissions: string[];
}

export class ChatError extends Error {
  constructor(readonly status: 400 | 403 | 404 | 409 | 503) {
    super('无法处理会话请求');
  }
}

const assistants: { assistantId: string; name: string; models: ModelSelection[] }[] = [
  { assistantId: 'general', name: '通用助手', models: ['auto', 'fast'] },
  { assistantId: 'writer', name: '写作助手', models: ['auto', 'fast', 'deep', { model: 'sample-pro' }] },
];

function available(user: Principal) {
  if (!user.sub || !user.permissions.includes('Assistant.Access')) throw new ChatError(403);
  return assistants;
}

function granted(user: Principal, id: string) {
  const assistant = available(user).find(item => item.assistantId === id);
  if (!assistant) throw new ChatError(403);
  return assistant;
}

function fields(value: unknown, keys: string[]): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value)
    && Object.keys(value).every(key => keys.includes(key));
}

function identifier(value: unknown): value is string {
  return typeof value === 'string' && /^[A-Za-z0-9_.-]{1,128}$/.test(value);
}

interface Conversation {
  runs: Map<string, Run>;
  owner: string;
  conversationId: string;
  assistantId: string;
  temporary: boolean;
}

export function memoryChatStore() {
  return {
    runs: new Map<string, Run>(),
    conversations: new Map<string, Conversation>(),
    created: new Map<string, Conversation>(),
  };
}

export function personalChat(execute?: Execute, store = memoryChatStore()) {
  const { runs, conversations, created } = store;

  function owned(user: Principal, id: string) {
    const row = conversations.get(id);
    if (!row || row.owner !== user.sub) throw new ChatError(404);
    granted(user, row.assistantId);
    return row;
  }

  function authorizedRun(user: Principal, runId: string) {
    const run = runs.get(runId);
    if (!run) throw new ChatError(404);
    owned(user, run.conversationId);
    return run;
  }

  return {
    assistants: (user: Principal) => structuredClone(available(user)),
    create(user: Principal, body: unknown) {
      if (!fields(body, ['requestId', 'assistantId', 'temporary']) ||
        !identifier(body.requestId) || !identifier(body.assistantId) ||
        (body.temporary !== undefined && typeof body.temporary !== 'boolean')) throw new ChatError(400);
      const { assistantId, temporary = false } = body;
      const key = JSON.stringify([user.sub, body.requestId]);
      const existing = created.get(key);
      if (existing && (existing.assistantId !== assistantId || existing.temporary !== temporary)) {
        throw new ChatError(409);
      }
      granted(user, assistantId);
      if (existing) return { conversationId: existing.conversationId };
      if (created.size >= 1000) throw new ChatError(503);
      const conversationId = randomUUID();
      const row = { runs: new Map<string, Run>(), owner: user.sub, conversationId, assistantId, temporary };
      conversations.set(conversationId, row);
      created.set(key, row);
      return { conversationId };
    },
    submit(user: Principal, id: string, body: unknown) {
      const row = owned(user, id);
      if (!fields(body, ['requestId', 'model', 'text', 'scope', 'parentMessageId', 'intent']) ||
        !identifier(body.requestId) || body.intent !== 'ask' || typeof body.text !== 'string' ||
        !body.text.trim() || body.text.length > 8000 || !fields(body.scope, ['mode']) ||
        body.scope.mode !== 'auto' || (body.parentMessageId !== undefined && !identifier(body.parentMessageId))) {
        throw new ChatError(400);
      }
      const { requestId, text, parentMessageId, model = 'auto' } = body;
      if (!isModelSelection(model)) throw new ChatError(400);
      const fingerprint = JSON.stringify([text, parentMessageId, model]);
      const existing = row.runs.get(requestId);
      if (existing && existing.fingerprint !== fingerprint) throw new ChatError(409);
      const options = granted(user, row.assistantId).models;
      if (!options.some(item => typeof model === 'string' ? model === item :
        typeof item === 'object' && item.model === model.model)) throw new ChatError(403);
      if (existing) return existing.ref;
      const previous = [...row.runs.values()];
      if (previous.at(-1)?.state === 'Running') throw new ChatError(409);
      const last = previous.findLast(run => run.state === 'Completed');
      if (parentMessageId !== last?.outputMessageId) throw new ChatError(409);
      if (!execute || runs.size >= 5000 || previous.length >= 200) throw new ChatError(503);

      // 单进程同步占用会话并登记幂等映射，再启动异步模型。
      const run = new Run(id, fingerprint, text, model, parentMessageId);
      row.runs.set(requestId, run);
      runs.set(run.ref.runId, run);
      const history = previous.filter(turn => turn.state === 'Completed').map(turn => ({
        text: turn.text, answer: turn.snapshot().segments.map(segment => segment.text).join(''),
      }));
      void run.start({
        userId: user.sub, runId: run.ref.runId, assistantId: row.assistantId,
        temporary: row.temporary, text, model, history,
      }, execute);
      return run.ref;
    },
    snapshot(user: Principal, id: string) {
      return authorizedRun(user, id).snapshot();
    },
    observe(user: Principal, id: string, cursor: string) {
      const run = authorizedRun(user, id);
      const after = Number(cursor);
      if (!/^\d+$/.test(cursor) || after > run.frames.length) throw new ChatError(400);
      return {
        subscribe: (send: Parameters<Run['subscribe']>[1]) => run.subscribe(after, send),
        finished: () => run.state !== 'Running',
      };
    },
    read(user: Principal, id: string) {
      const { conversationId, assistantId, temporary, runs } = owned(user, id);
      const turns = [...runs.values()].map(run => ({
        ...run.snapshot(), parentMessageId: run.parentMessageId, text: run.text, model: run.model,
      }));
      return { conversationId, assistantId, temporary, turns };
    },
  };
}
