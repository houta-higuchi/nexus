import { randomUUID } from 'node:crypto';
import type { ModelSelection } from '@nexus/model-contracts';
import { ChatError } from './error.js';
import { Run, type Execute } from './run.js';

interface Principal { sub: string; permissions: readonly string[] }
interface Draft {
  name: string;
  prompt: string;
  audience: 'all' | 'repair';
  models: ModelSelection[];
}
export interface AssistantBinding {
  source: string;
  revision: number;
  version: number;
}
interface Version extends Draft { version: number }
interface Release {
  assistantId: string;
  revision: number;
  active: number | null;
  versions: Version[];
  draft?: Draft;
  preview?: string;
  history: { revision: number; action: string; actor: string; at: string; active: number | null }[];
}

function manage(user: Principal) {
  if (!user.sub || !user.permissions.includes('AiAdmin.Access') ||
      !user.permissions.includes('AiAdmin.Assistants.Manage')) throw new ChatError(403);
}

function fields(value: unknown, keys: string[]): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value)
    && Object.keys(value).every(k => keys.includes(k));
}

function validDraft(value: unknown, id: string): value is Draft {
  if (!fields(value, ['name', 'prompt', 'audience', 'models'])) return false;
  const { name, prompt, audience, models } = value;
  return typeof name === 'string' && !!name.trim() && name.length <= 32 &&
    typeof prompt === 'string' && !!prompt.trim() && prompt.length <= 200 &&
    (audience === 'repair' || (id !== 'repair' && audience === 'all')) &&
    Array.isArray(models) && models.includes('auto') && models.length <= 4 &&
    models.every(m => m === 'auto' || m === 'fast' || m === 'deep' ||
      (fields(m, ['model']) && m.model === 'sample-pro')) &&
    new Set(models.map(m => JSON.stringify(m))).size === models.length;
}

async function preview(assistantId: string, draft: Draft, execute: Execute) {
  const run = new Run('preview', '', '请介绍你的能力。', 'auto', { mode: 'auto' });
  await run.start({
    assistantId, prompt: draft.prompt, userId: 'preview', runId: run.ref.runId,
    text: run.text, scope: run.scope, model: run.model, history: [], filtered: 0,
    temporary: true, evidence: run.evidence, recordStop() {}, recordContext() {}, recordTool() {},
  }, execute);
  if (run.state !== 'Completed') throw new ChatError(409);
  return run.snapshot().segments.map(s => s.text).join('');
}

export function createAssistantReleases() {
  const source = randomUUID();
  const entries = new Map<string, Release>();
  function seed(assistantId: string, name: string, prompt: string, models: ModelSelection[]) {
    const audience = assistantId === 'repair' ? 'repair' : 'all';
    entries.set(assistantId, {
      assistantId, revision: 0, active: 1, history: [],
      versions: [{ name, prompt, audience, models, version: 1 }],
    });
  }
  seed('general', '通用助手', '请回答通用问题。', ['auto', 'fast']);
  seed('repair', '维修助手', '请回答通用问题。', ['auto', 'fast']);
  seed('writer', '写作助手', '请提供写作提纲。', ['auto', 'fast', 'deep', { model: 'sample-pro' }]);

  function current(user: Principal, row: Release) {
    if (!user.sub || !user.permissions.includes('Assistant.Access')) throw new ChatError(403);
    const version = row.active && row.versions[row.active - 1];
    if (version && (version.audience === 'all' || user.permissions.includes('Assistant.Repair'))) return version;
  }

  // 单进程目录丢失后，不能把旧绑定指向恰巧同号的新版本。
  function resolve(user: Principal, id: string, binding: AssistantBinding) {
    const row = entries.get(id);
    if (!row || binding.source !== source || !current(user, row) ||
        row.history.some(event => event.revision > binding.revision && event.action === 'disable')) return;
    const original = row.versions[binding.version - 1];
    if (original && (original.audience === 'all' || user.permissions.includes('Assistant.Repair'))) {
      return { assistantVersion: binding.version, prompt: original.prompt };
    }
  }

  return {
    resolve,
    available(user: Principal) {
      return [...entries.values()].flatMap(row => {
        const version = current(user, row);
        if (!version) return [];
        return [{ assistantId: row.assistantId, name: version.name, models: structuredClone(version.models) }];
      });
    },
    bind(user: Principal, id: string) {
      const row = entries.get(id);
      const version = row && current(user, row);
      if (!version) throw new ChatError(403);
      const binding: AssistantBinding = { source, revision: row.revision, version: version.version };
      return {
        ...structuredClone(version), binding,
        verifyAssistant() {
          if (!resolve(user, id, binding)) throw new ChatError(403);
        },
      };
    },
    directory(user: Principal) {
      manage(user);
      return structuredClone([...entries.values()]);
    },
    async change(user: Principal, body: unknown, execute: Execute) {
      manage(user);
      const keys = ['assistantId', 'revision', 'action'];
      if (!fields(body, [...keys, 'draft', 'version'])) throw new ChatError(400);
      const { assistantId, revision, action, draft, version } = body;
      if (typeof assistantId !== 'string' || !/^[a-z][a-z0-9-]{0,31}$/.test(assistantId) ||
          typeof revision !== 'number' || !Number.isSafeInteger(revision) || revision < 0 ||
          !fields(body, action === 'save' ? [...keys, 'draft'] : action === 'rollback' ? [...keys, 'version'] : keys)) throw new ChatError(400);
      const original = entries.get(assistantId);
      if ((original?.revision ?? 0) !== revision) throw new ChatError(409);
      const row: Release = original ? { ...original } : {
        assistantId, revision: 0, active: null, versions: [], history: [],
      };
      switch (action) {
        case 'save':
          if (!validDraft(draft, assistantId)) throw new ChatError(400);
          row.draft = structuredClone(draft);
          delete row.preview;
          break;
        case 'test':
          if (!row.draft) throw new ChatError(409);
          row.preview = await preview(assistantId, row.draft, execute);
          if (entries.get(assistantId) !== original) throw new ChatError(409);
          break;
        case 'publish':
          if (!row.draft || !row.preview) throw new ChatError(409);
          row.active = row.versions.length + 1;
          row.versions = [...row.versions, { ...row.draft, version: row.active }];
          delete row.draft;
          delete row.preview;
          break;
        case 'rollback':
          if (typeof version !== 'number' || !Number.isSafeInteger(version) || version < 1) throw new ChatError(400);
          if (!row.versions[version - 1] || row.active === version) throw new ChatError(409);
          row.active = version;
          break;
        case 'disable':
          if (!row.active) throw new ChatError(409);
          row.active = null;
          break;
        default: throw new ChatError(400);
      }
      row.revision++;
      row.history.push({ action, revision: row.revision, actor: user.sub, at: new Date().toISOString(), active: row.active });
      entries.set(assistantId, row);
      return { revision: row.revision, preview: row.preview };
    },
  };
}

export type AssistantReleases = ReturnType<typeof createAssistantReleases>;
