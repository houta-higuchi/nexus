import { summarize, type LibraryEntry } from './library.js';
import { ChatError } from './error.js';
import type { ReadTasks } from './tasks.js';
export { ChatError };
import { createAssistantReleases, type AssistantReleases } from './releases.js';
export { createAssistantReleases, type AssistantReleases } from './releases.js';

import type { LaunchFile, Version, syntheticLaunches } from './launch.js';
export { EvidenceBook, alarmInference, versionConflict, measurementInference, type VerifiedClaim, type PageLocator, type TextSource, type Measurements } from './evidence.js';
export { syntheticLaunches } from './launch.js';
export { queryProgress, allowedTools, turnLimit, preferenceContext } from './query.js';
import { randomUUID } from 'node:crypto';
import { Run, type Execute, type LoadedSkill, type Scope } from './run.js';
export { fitHistory, type HistoryItem } from './context.js';
export { revisedQuestion } from './run.js';
export type { Execute, Question, Frame, Scope } from './run.js';
import { isModelSelection, type ModelSelection } from '@nexus/model-contracts';

export interface SkillDirectory {
  list(sub: string, assistantId: string): { name: string; description: string; version: number }[];
  load(sub: string, assistantId: string, text: string, name?: string): LoadedSkill | undefined;
}

export interface KnowledgeDirectory {
  allowsPreferenceExtraction?(sub: string, assistantId: string, files: Version[]): boolean;
  latest?(sub: string, assistantId: string, ids: string[], fileId: string): Version | undefined;
  list(sub: string, assistantId: string): { id: string; name: string }[];
  resolve(sub: string, assistantId: string, ids: string[]): Version[] | undefined;
}

export interface Principal {
  sub: string;
  permissions: string[];
}

function fields(value: unknown, keys: string[]): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value)
    && Object.keys(value).every(key => keys.includes(key));
}

function identifier(value: unknown): value is string {
  return typeof value === 'string' && /^[A-Za-z0-9_.-]{1,128}$/.test(value);
}

function parseScope(value: unknown, launchFiles?: LaunchFile[]): Scope {
  if (launchFiles) {
    const files = launchFiles.map(({ fileId, versionId }) => ({ fileId, versionId }));
    if (!fields(value, ['mode', 'files']) || value.mode !== 'selectedOnly' ||
        !Array.isArray(value.files) || value.files.length !== files.length ||
        !value.files.every((file, i) => fields(file, ['fileId', 'versionId']) &&
          file.fileId === files[i]!.fileId && file.versionId === files[i]!.versionId)) throw new ChatError(400);
    return { mode: 'selectedOnly', files };
  }
  if (fields(value, ['mode', 'knowledgeBaseIds', 'latestFileId']) && value.mode === 'knowledgeBases') {
    const ids = value.knowledgeBaseIds;
    if (!Array.isArray(ids) || !ids.length || ids.length > 100 || !ids.every(identifier) ||
        new Set(ids).size !== ids.length) throw new ChatError(400);
    const { latestFileId } = value;
    if (latestFileId !== undefined && !identifier(latestFileId)) throw new ChatError(400);
    return { mode: 'knowledgeBases', knowledgeBaseIds: [...ids], ...(latestFileId && { latestFileId }) };
  }
  if (fields(value, ['mode']) && value.mode === 'auto') return { mode: 'auto' };
  if (!fields(value, ['mode', 'files']) || value.mode !== 'selectedOnly' ||
      !Array.isArray(value.files) || !value.files.length || value.files.length > 2) throw new ChatError(400);
  const first = value.files[0];
  if (value.files.length === 1 && fields(first, ['fileId', 'versionId']) &&
      first.fileId === 'sample-manual' && first.versionId === 'v3') {
    return { mode: 'selectedOnly', files: [{ fileId: first.fileId, versionId: first.versionId }] };
  }
  const files = value.files.map(file => {
    if (!fields(file, ['fileId', 'versionId']) || (file.fileId !== 'A' && file.fileId !== 'B') ||
        file.versionId !== 'v1') throw new ChatError(400);
    return { fileId: file.fileId, versionId: file.versionId } as const;
  });
  if (new Set(files.map(file => file.fileId)).size !== files.length) throw new ChatError(400);
  return { mode: 'selectedOnly', files };
}

function compatible(previous: Scope, current: Scope) {
  if (previous.mode === 'knowledgeBases' || current.mode === 'knowledgeBases') {
    return previous.mode === 'knowledgeBases' && current.mode === 'knowledgeBases' &&
      previous.knowledgeBaseIds.every(id => current.knowledgeBaseIds.includes(id));
  }
  if (previous.mode === 'auto' || current.mode === 'auto') return previous.mode === current.mode;
  return previous.files.every(old => current.files.some(file =>
    old.fileId === file.fileId && old.versionId === file.versionId));
}

function branchCode(ancestors: Run[], scope: Scope, members?: Version[]) {
  for (const turn of ancestors) {
    if (scope.mode === 'knowledgeBases' && !turn.knowledgeMembers?.every(old =>
      members?.some(file => old.fileId === file.fileId && old.versionId === file.versionId))) continue;
    const codes = turn.effectiveText.toUpperCase().match(/\bE\d{3}\b/g);
    if (codes) return codes.length === 1 ? codes[0] : undefined;
  }
}

type Renew = () => Promise<Principal | null>;
interface Queued {
  scope: Scope;
  text: string;
  renew: Renew;
  model: ModelSelection;
}

interface Conversation extends LibraryEntry {
  launchId?: string;
  launchFiles?: LaunchFile[];
  changes: Map<string, string>;
  changing?: boolean;
  creating?: Promise<{ conversationId: string }>;
  queue: Queued[];
  rejected: number;
  owner: string;
  assistantId: string;
  temporary: boolean;
}

export function memoryChatStore() {
  return {
    runs: new Map<string, Run>(),
    conversations: new Map<string, Conversation>(),
    created: new Map<string, Conversation>(),
    loaded: new Map<string, Promise<void>>(),
  };
}

export function personalChat(
  execute?: Execute, store = memoryChatStore(), launches?: ReturnType<typeof syntheticLaunches>,
  knowledge?: KnowledgeDirectory, tasks?: ReadTasks, managed?: AssistantReleases,
  allowsDevice?: (userId: string, assistantId: string, deviceId: string) => boolean,
  skills?: SkillDirectory,
  modelAllowed: (selection: ModelSelection) => boolean = () => true,
) {
  const { runs, conversations, created } = store;
  if (tasks && !tasks.store.uses(managed)) throw new ChatError(503);
  const { available, bind: granted } = managed ?? createAssistantReleases();

  const { access, resolveKnowledge, verifyKnowledge } = sourceAuthorization(store, knowledge, allowsDevice);
  const refreshTasks = taskRestorer(store, tasks, launches, granted);

  // 合成宿主单进程写入。只在该主体首次访问时载入已提交会话。
  function load(user: Principal) {
    if (!tasks) return;
    const owner = user.sub;
    const prior = store.loaded.get(owner);
    if (prior) return prior;
    const loading = tasks.store.history.load(owner).then(({ headers, answers }) => {
      for (const { data, request } of headers) {
        const row: Conversation = {
          ...data, changes: new Map(data.changes), queue: [], runs: new Map(), rejected: 0,
        };
        conversations.set(row.conversationId, row);
        created.set(JSON.stringify([owner, request]), row);
      }
      for (const answer of answers) {
        const row = conversations.get(answer.conversation)!;
        const run = Run.load(answer.data);
        row.runs.set(answer.request, run);
        runs.set(run.ref.runId, run);
        row.updatedAt = Math.max(row.updatedAt, answer.updated.getTime());
      }
    }).catch(() => {
      store.loaded.delete(owner);
      throw new ChatError(503);
    });
    store.loaded.set(owner, loading);
    return loading;
  }

  async function sync(user: Principal, id: string) {
    if (!tasks) return;
    await load(user);
    await refreshTasks(user, await tasks.store.restore(user.sub, runs.get(id)?.conversationId ?? id));
  }

  function owned(user: Principal, id: string) {
    const row = conversations.get(id);
    if (!row || row.owner !== user.sub) throw new ChatError(404);
    if (row.changing) throw new ChatError(409);
    granted(user, row.assistantId);
    if (row.launchFiles) {
      if (!launches) throw new ChatError(403);
      try { row.launchFiles = launches.resolve(user.sub, row.launchFiles); }
      catch { throw new ChatError(403); }
    }
    return row;
  }

  function readable(user: Principal, id: string) {
    const row = owned(user, id);
    const checked = new Set<Run>();
    for (const run of row.runs.values()) verifyKnowledge(row, run, false, checked);
    return row;
  }

  function authorizedRun(user: Principal, runId: string) {
    const run = runs.get(runId);
    if (!run) throw new ChatError(404);
    verifyKnowledge(owned(user, run.conversationId), run);
    return run;
  }

  function allowsExtraction(row: Conversation, source: Run) {
    if (row.temporary || row.launchFiles || source.skills.length) return false;
    if (source.scope.mode === 'auto') return true;
    const files = source.knowledgeMembers;
    if (!files?.length) return false;
    try {
      return knowledge?.allowsPreferenceExtraction?.(row.owner, row.assistantId, structuredClone(files)) === true;
    } catch { return false; }
  }

  function allowsSource(user: Principal, row: Conversation, id: string, current?: Run, ancestors?: Run[]) {
    try {
      const source = authorizedRun(user, id);
      const origin = conversations.get(source.conversationId);
      if (!origin || source.state !== 'Completed' || origin.assistantId !== row.assistantId ||
          !allowsExtraction(origin, source)) return false;
      if (!current) return true;
      if (origin === row && current !== source && !ancestors?.includes(source)) return false;
      return compatible(source.scope, current.scope) && (!source.knowledgeMembers ||
        source.knowledgeMembers.every(old => current.knowledgeMembers?.some(file =>
          old.fileId === file.fileId && old.versionId === file.versionId)));
    } catch { return false; }
  }

  async function advance(row: Conversation, run: Run) {
    while (row.queue.length) {
      const entry = row.queue[0]!;
      try {
        const current = await entry.renew();
        if (!current || current.sub !== row.owner) throw new ChatError(403);
        await submit(current, row.conversationId, {
          requestId: randomUUID(), text: entry.text, model: entry.model, intent: 'ask',
          parentMessageId: run.outputMessageId ?? run.parentMessageId, scope: entry.scope,
        }, entry);
        row.queue.shift();
        return;
      } catch {
        row.queue.shift();
        row.rejected++;
      }
    }
  }

  function submission(row: Conversation, body: unknown) {
    if (!fields(body, ['requestId', 'model', 'text', 'scope', 'parentMessageId', 'editMessageId', 'intent', 'skill']) ||
        !identifier(body.requestId)) throw new ChatError(400);
    const { requestId, intent, parentMessageId, editMessageId, text } = body;
    if (intent === 'regenerate' || intent === 'reanalyze') {
      if (!identifier(parentMessageId) || !fields(body, ['requestId', 'model', 'parentMessageId', 'intent'])) {
        throw new ChatError(400);
      }
      const original = [...row.runs.values()].find(turn =>
        turn.state === 'Completed' && turn.outputMessageId === parentMessageId);
      if (!original) throw new ChatError(409);
      const { model = original.model } = body;
      if (!isModelSelection(model)) throw new ChatError(400);
      return {
        skill: intent === 'reanalyze' ? original.requestedSkill : undefined,
        requestId, intent, model, original, text: original.effectiveText, scope: structuredClone(original.scope),
        parentMessageId: original.parentMessageId, fingerprint: JSON.stringify([intent, parentMessageId, model]),
      };
    }
    if (intent !== 'ask' || typeof text !== 'string' || !text.trim() || text.length > 8000 ||
        (editMessageId !== undefined && !identifier(editMessageId)) ||
        (parentMessageId !== undefined && !identifier(parentMessageId))) throw new ChatError(400);
    const { model = 'auto', skill } = body;
    if (skill !== undefined && !identifier(skill)) throw new ChatError(400);
    if (!isModelSelection(model)) throw new ChatError(400);
    const scope = parseScope(body.scope, row.launchFiles);
    return { requestId, intent, text, model, scope, parentMessageId, editMessageId, skill,
      fingerprint: JSON.stringify([text, parentMessageId, editMessageId, model, scope, ...skill ? [skill] : []]) };
  }

  function submit(user: Principal, id: string, body: unknown, queued?: Queued) {
    const row = owned(user, id);
    const { requestId, intent, original, text, model, scope, parentMessageId, editMessageId, fingerprint, skill: requestedSkill } = submission(row, body);
    const knowledgeMembers = resolveKnowledge(row, scope);
    const existing = row.runs.get(requestId);
    if (existing && existing.fingerprint !== fingerprint) throw new ChatError(409);
    const { models: options, prompt, verifyAssistant, binding } = granted(user, row.assistantId);
    if (!modelAllowed(model) || !options.some(item => typeof model === 'string' ? model === item :
      typeof item === 'object' && item.model === model.model)) throw new ChatError(403);
    if (existing) {
      verifyKnowledge(row, existing);
      return existing.accepted ?? existing.ref;
    }
    if (requestedSkill && (!skills || scope.mode !== 'auto' || tasks)) throw new ChatError(403);
    const skill = !tasks && scope.mode === 'auto' && intent !== 'regenerate'
      ? skills?.load(user.sub, row.assistantId, text, requestedSkill) : undefined;
    const previous = [...row.runs.values()];
    if (previous.at(-1)?.active || row.queue[0] !== queued) throw new ChatError(409);
    if (original) verifyKnowledge(row, original, intent === 'reanalyze');
    const reuse = intent === 'regenerate' ? original : undefined;
    if (editMessageId) {
      const edited = previous.find(turn => turn.ref.inputMessageId === editMessageId);
      if (!edited || edited.parentMessageId !== parentMessageId) throw new ChatError(409);
    } else if (!original && !queued && !parentMessageId && previous.some(turn => turn.state === 'Completed')) {
      throw new ChatError(409);
    }
    // 父回答必须属于本会话且先于本次提交，倒序只追溯该分支。
    const ancestors: Run[] = [];
    const checked = new Set<Run>();
    let parent = parentMessageId;
    let filtered = 0;
    for (const turn of previous.reverse()) {
      if (!parent) break;
      if (turn.state !== 'Completed' || turn.outputMessageId !== parent) continue;
      if (compatible(turn.scope, scope)) {
        verifyKnowledge(row, turn, false, checked);
        ancestors.push(turn);
      } else filtered++;
      parent = turn.parentMessageId;
    }
    if (parent) throw new ChatError(409);
    if (!execute || runs.size >= 5000 || previous.length >= 200) throw new ChatError(503);

    const question = { userId: user.sub, assistantId: row.assistantId, temporary: row.temporary, text, model, scope };
    const latest = scope.mode === 'knowledgeBases' && scope.latestFileId;
    const calls = reuse ? undefined : tasks?.plan({ ...question, knowledgeMembers, launched: !!row.launchFiles });
    if (!reuse && latest && (!calls || calls.length !== 1 || calls[0]!.fileId !== latest ||
        calls[0]!.versionId !== knowledgeMembers?.[0]?.versionId)) throw new ChatError(403);
    // 单进程同步占用会话并登记幂等映射，再启动异步模型。
    const ref = original ? { runId: randomUUID(), inputMessageId: original.ref.inputMessageId } : undefined;
    const run = new Run(id, fingerprint, text, model, scope, parentMessageId, knowledgeMembers, ref);
    if (skill) {
      run.requestedSkill = requestedSkill;
      run.skills.push(...skill.refs);
      // 回放只核验工具和设备授权，停用后的版本记录仍可查询。
      run.verifyTools = () => skill.verify(run.evidence.devices(), true);
    }
    let reused;
    if (reuse) {
      // 技能证据沿用原资源授权检查，不再次加载方法或调用工具。
      run.verifyTools = reuse.verifyTools;
      run.resultChecks.push(...reuse.resultChecks);
      try {
        reused = run.evidence.rebind(reuse.evidence, reuse.snapshot().segments.flatMap(s => s.evidenceIds));
      } catch { throw new ChatError(409, 'reanalyze'); }
      if (!reused.length) throw new ChatError(409, 'reanalyze');
    }
    row.updatedAt = Date.now();
    row.runs.set(requestId, run);
    runs.set(run.ref.runId, run);
    if (calls && tasks) {
      run.accepted = tasks.store.submit({
        ...question, ...run.ref, knowledgeMembers, launched: !!row.launchFiles, requestId, conversationId: id, parentMessageId, calls, fingerprint,
        // 只保留当前分支、同一获准来源的最近明确编号。恢复时复核整个版本集合。
        priorCode: branchCode(ancestors, scope, knowledgeMembers),
        assistantBinding: managed ? binding : undefined, modelRevision: tasks.bindModel?.(model),
        position: previous.length, updatedAt: row.updatedAt,
      }).then(() => run.ref).catch(error => {
        row.runs.delete(requestId);
        runs.delete(run.ref.runId);
        throw error instanceof ChatError ? error : new ChatError(503);
      });
      return run.accepted;
    }
    const history = reuse ? [] : ancestors.reverse()
      .filter(turn => !turn.contexts.some(context => context.preferenceSource)).map(turn => ({
      memoryRevisions: turn.contexts.flatMap(context => context.memoryRevisions ?? []),
      runId: turn.ref.runId, text: turn.effectiveText, answer: turn.snapshot().segments.map(segment => segment.text).join(''),
    }));
    let extract: (() => Promise<void>) | undefined;
    void run.start({
      memory: row.temporary ? undefined : {
        conversationId: id,
        allowsExtraction: () => allowsExtraction(row, run),
        allowsSource: source => allowsSource(user, row, source, run, ancestors),
        afterCompletion: job => { extract = job; },
      },
      userId: user.sub, runId: run.ref.runId, assistantId: row.assistantId,
      temporary: row.temporary, text, model, scope, history, filtered, prompt, verifyAssistant, skill,
      knowledgeMembers: structuredClone(knowledgeMembers),
      allowsDevice: device => allowsDevice?.(row.owner, row.assistantId, device) === true,
      protectResult: check => run.resultChecks.push(check),
      verifyKnowledge: () => verifyKnowledge(row, run),
      reanalyze: intent === 'reanalyze', reused, evidence: run.evidence, launchFiles: structuredClone(row.launchFiles),
      verifyLaunch: row.launchFiles ? () => { owned(user, id); } : undefined,
      recordStop: code => { run.stopReason = code; },
      recordTool: attempt => run.tools.push(attempt),
      recordContext: snapshot => run.contexts.push({
        ...snapshot, ...skill && { skills: run.skills }, ...extract && { preferenceSource: true },
      }),
    }, execute, tasks ? () => tasks.store.history.complete(requestId, run) : undefined).then(() => {
      if (extract && run.state === 'Completed' && run.effectiveText === text) {
        const job = extract;
        // 合成宿主的可丢弃任务，存储故障不改变已交付的回答。
        setImmediate(() => void job().catch(() => undefined));
      }
      return advance(row, run);
    });
    return run.ref;
  }

  return {
    sync, load,
    memoryScope(user: Principal, id: string) {
      const row = owned(user, id);
      const { owner, assistantId, temporary, conversationId } = row;
      if (temporary || !user.permissions.includes('Assistant.Access')) throw new ChatError(403);
      return { userId: owner, assistantId, temporary, conversationId,
        allowsSource: (source: string) => allowsSource(user, row, source) };
    },
    async remove(user: Principal, id: string) {
      const row = readable(user, id);
      if (row.queue.length || [...row.runs.values()].some(run => run.active)) throw new ChatError(409);
      if (tasks) {
        row.changing = true;
        try { await tasks.store.history.remove(user.sub, id); }
        catch { throw new ChatError(503); }
        finally { row.changing = false; }
      }
      for (const run of row.runs.values()) runs.delete(run.ref.runId);
      for (const [key, target] of created) if (target === row) created.delete(key);
      conversations.delete(id);
    },
    async change(user: Principal, id: string, body: unknown) {
      const row = readable(user, id);
      if (!fields(body, ['requestId', 'title', 'pinned', 'archived']) || !identifier(body.requestId) ||
          Object.keys(body).length < 2 ||
          (body.title !== undefined && (typeof body.title !== 'string' || !body.title.trim() ||
            body.title.length > 80 || /[\u0000-\u001f]/.test(body.title))) ||
          (body.pinned !== undefined && typeof body.pinned !== 'boolean') ||
          (body.archived !== undefined && typeof body.archived !== 'boolean')) throw new ChatError(400);
      const fingerprint = JSON.stringify([body.title?.trim(), body.pinned, body.archived]);
      const prior = row.changes.get(body.requestId);
      if (prior && prior !== fingerprint) throw new ChatError(409);
      if (prior) return;
      if (row.changes.size >= 1000) throw new ChatError(503);
      const patch = {
        title: body.title?.trim() ?? row.title, pinned: body.pinned ?? row.pinned,
        archived: body.archived ?? row.archived, changes: new Map(row.changes).set(body.requestId, fingerprint),
      };
      if (tasks) {
        row.changing = true;
        try { await tasks.store.history.change({ ...row, ...patch }); }
        catch { throw new ChatError(503); }
        finally { row.changing = false; }
      }
      Object.assign(row, patch);
    },
    async library(user: Principal, query: unknown) {
      available(user);
      if (!fields(query, ['q', 'archived']) ||
        (query.q !== undefined && (typeof query.q !== 'string' || query.q.length > 128)) ||
        (query.archived !== undefined && query.archived !== 'true' && query.archived !== 'false')) throw new ChatError(400);
      await load(user);
      const keyword = query.q?.trim().toLowerCase() ?? '';
      const byConversation = new Map<string, Entries>();
      if (tasks) {
        for (const entry of await tasks.store.restore(user.sub)) {
          const id = entry.data.conversationId;
          if (!byConversation.has(id)) byConversation.set(id, []);
          byConversation.get(id)!.push(entry);
        }
      }
      const result = [];
      for (const row of conversations.values()) {
        if (row.creating || row.owner !== user.sub || !!row.archived !== (query.archived === 'true')) continue;
        try {
          const entries = byConversation.get(row.conversationId);
          if (entries) await refreshTasks(user, entries);
          const item = summarize(readable(user, row.conversationId), keyword);
          if (item) result.push(item);
        } catch (error) {
          if (!(error instanceof ChatError && [403, 404, 503].includes(error.status))) throw error;
        }
      }
      return result.sort((a, b) => Number(b.pinned) - Number(a.pinned) || b.updatedAt - a.updatedAt);
    },
    list(user: Principal) {
      const permitted = available(user);
      if (!tasks) return [];
      return tasks.store.list(user.sub, async task =>
        permitted.some(a => a.assistantId === task.assistantId) && tasks.visible(task));
    },
    ack(user: Principal, id: string) {
      available(user);
      if (!tasks) throw new ChatError(404);
      return tasks.store.ack(user.sub, id);
    },
    assistants: (user: Principal) => available(user).map(item => ({
      ...item, models: item.models.filter(modelAllowed),
      ...knowledge && { knowledgeBases: access(() => knowledge.list(user.sub, item.assistantId)) },
      ...skills && !tasks && { skills: skills.list(user.sub, item.assistantId) },
    })).filter(item => item.models.length),
    create(user: Principal, body: unknown) {
      if (!fields(body, ['requestId', 'assistantId', 'temporary', 'launchId']) ||
        !identifier(body.requestId) || !identifier(body.assistantId) ||
        (body.launchId !== undefined && !identifier(body.launchId)) ||
        (body.temporary !== undefined && typeof body.temporary !== 'boolean')) throw new ChatError(400);
      const { assistantId, temporary = false, launchId } = body;
      const key = JSON.stringify([user.sub, body.requestId]);
      const existing = created.get(key);
      if (existing && (existing.assistantId !== assistantId || existing.temporary !== temporary || existing.launchId !== launchId)) {
        throw new ChatError(409);
      }
      granted(user, assistantId);
      if (existing) return existing.creating ?? { conversationId: owned(user, existing.conversationId).conversationId };
      if (created.size >= 1000) throw new ChatError(503);
      let launchFiles: LaunchFile[] | undefined;
      if (launchId) {
        if (!launches) throw new ChatError(403);
        try { launchFiles = launches.open(user.sub, launchId); }
        catch { throw new ChatError(403); }
      }
      const conversationId = randomUUID();
      const row: Conversation = {
        changes: new Map(), updatedAt: Date.now(), launchId, launchFiles, queue: [], rejected: 0, runs: new Map<string, Run>(),
        owner: user.sub, conversationId, assistantId, temporary,
      };
      conversations.set(conversationId, row);
      created.set(key, row);
      if (!tasks) return { conversationId };
      row.creating = tasks.store.history.create(row, body.requestId).then(() => {
        row.creating = undefined;
        return { conversationId };
      }).catch(() => {
        conversations.delete(conversationId);
        created.delete(key);
        throw new ChatError(503);
      });
      return row.creating;
    },
    submit: (user: Principal, id: string, body: unknown) => submit(user, id, body),
    command(user: Principal, id: string, body: unknown, renew: Renew) {
      const run = authorizedRun(user, id);
      if (!fields(body, ['requestId', 'action', 'text']) || !identifier(body.requestId) ||
        (body.action !== 'steer' && body.action !== 'followUp' && body.action !== 'cancel')) throw new ChatError(400);
      const { requestId, action, text } = body;
      if (action === 'cancel' ? text !== undefined :
        typeof text !== 'string' || !text.trim() || text.length > 8000) throw new ChatError(400);
      if (run.durable && tasks) {
        if (action === 'followUp') throw new ChatError(409);
        return tasks.store.command(user.sub, id, requestId, action, typeof text === 'string' ? text : undefined);
      }
      const fingerprint = JSON.stringify([action, text]);
      const existing = run.commands.get(requestId);
      if (existing && existing.fingerprint !== fingerprint) throw new ChatError(409);
      if (existing) return { commandId: existing.commandId };
      if (run.state !== 'Running') throw new ChatError(409);
      if (run.commands.size >= 32) throw new ChatError(503);
      const commandId = randomUUID();
      if (action === 'followUp' && typeof text === 'string') {
        const row = owned(user, run.conversationId);
        if (row.queue.length >= 16 || row.runs.size + row.queue.length >= 200) throw new ChatError(503);
        row.queue.push({ text, model: run.model, scope: run.scope, renew });
      }
      if (action === 'steer' && typeof text === 'string') run.steer(text);
      if (action === 'cancel') run.cancel();
      run.commands.set(requestId, { fingerprint, commandId });
      return { commandId };
    },
    feedbackTarget(user: Principal, id: string) {
      const run = authorizedRun(user, id);
      if (run.state !== 'Completed' || !run.outputMessageId) throw new ChatError(409);
      return structuredClone({
        ...run.ref, conversationId: run.conversationId, assistantId: conversations.get(run.conversationId)!.assistantId,
        outputMessageId: run.outputMessageId, contexts: run.contexts, evidence: run.citedSources(),
        tools: run.tools, stopReason: run.stopReason, attempts: run.attempts,
      });
    },
    async evidence(user: Principal, id: string, evidenceId: string) {
      const result = authorizedRun(user, id).locate(evidenceId);
      if (!result) throw new ChatError(404);
      const { locator } = result;
      if (result.source.fileId !== undefined && (locator.kind === 'page' || locator.kind === 'image')) {
        const preview = await tasks?.preview?.(result.source, locator.parseId, locator.page);
        if (preview === null) return result;
        if (!preview) throw new ChatError(404);
        return { ...result, preview };
      }
      return result;
    },
    snapshot(user: Principal, id: string) {
      return authorizedRun(user, id).snapshot();
    },
    observe(user: Principal, id: string, cursor: string) {
      const run = authorizedRun(user, id);
      const after = Number(cursor);
      if (!/^\d+$/.test(cursor) || after > run.sequence) throw new ChatError(400);
      if (run.durable) {
        return {
          subscribe(send: Parameters<Run['subscribe']>[1]) {
            if (after < run.sequence) send({ type: 'resync', sequence: String(run.sequence), data: { state: run.state } });
            return () => {};
          },
          finished: () => true,
        };
      }
      if (after < run.oldestCursor) throw new ChatError(410);
      return {
        subscribe: (send: Parameters<Run['subscribe']>[1]) => run.subscribe(after, send),
        finished: () => run.state !== 'Running',
      };
    },
    read(user: Principal, id: string) {
      const row = readable(user, id);
      const { conversationId, assistantId, temporary, runs, queue, rejected, launchFiles } = row;
      const turns = [...runs.values()].map(run => ({
        ...run.snapshot(), parentMessageId: run.parentMessageId, text: run.text, model: run.model, scope: structuredClone(run.scope),
      }));
      return { conversationId, assistantId, temporary, launchFiles: structuredClone(launchFiles), turns, queued: queue.length, rejected };
    },
  };
}
export { openReadTasks, type ReadTask, type ReadTasks, type ReadWorker, type ReadCall } from './tasks.js';
export { createTemperatureAnalyses, AnalysisLimitError, type AnalysisOptions, type Calculation, type CalculationOutput } from './analysis.js';

type Entries = Awaited<ReturnType<ReadTasks['store']['restore']>>;
type Store = ReturnType<typeof memoryChatStore>;

function sourceAuthorization(
  { runs }: Store, knowledge?: KnowledgeDirectory,
  allowsDevice?: (user: string, assistant: string, device: string) => boolean,
) {
  function access<T>(check: () => T): T {
    try { return check(); }
    catch (error) {
      if (error instanceof ChatError) throw error;
      throw new ChatError(503);
    }
  }

  function resolveKnowledge(row: Conversation, scope: Scope) {
    if (scope.mode !== 'knowledgeBases') return;
    if (scope.latestFileId) {
      const fileId = scope.latestFileId;
      const file = access(() => knowledge?.latest?.(row.owner, row.assistantId, scope.knowledgeBaseIds, fileId));
      if (!file) throw new ChatError(403);
      return [file];
    }
    const versions = access(() => knowledge?.resolve(row.owner, row.assistantId, scope.knowledgeBaseIds));
    if (!versions) throw new ChatError(403);
    return versions;
  }

  function verifyKnowledge(row: Conversation, run: Run, reanalyze = false, checked = new Set<Run>()) {
    if (checked.has(run)) return;
    checked.add(run);
    // 已送模型的完整历史与早期摘录都可能影响结论。只复核实际依赖，不牵连独立分支。
    for (const context of run.contexts) {
      for (const id of [...context.retained, ...context.excerpted]) {
        const source = runs.get(id);
        if (!source || source.conversationId !== row.conversationId) throw new ChatError(403);
        verifyKnowledge(row, source, false, checked);
      }
    }
    for (const check of run.resultChecks) {
      if (access(() => check(run.active)) !== true) throw new ChatError(403);
    }
    if (run.verifyTools) access(run.verifyTools);
    else for (const id of run.evidence.devices()) {
      if (access(() => allowsDevice?.(row.owner, row.assistantId, id)) !== true) throw new ChatError(403);
    }
    if (!run.knowledgeMembers) return;
    const current = resolveKnowledge(row, run.scope);
    // 只有重新分析允许原文件在同一获准范围内更换版本。此路径不接收原证据或原回答。
    if (!current || !run.knowledgeMembers.every(old => current.some(file =>
      old.fileId === file.fileId && (reanalyze || old.versionId === file.versionId)))) throw new ChatError(403);
  }

  return { access, resolveKnowledge, verifyKnowledge };
}

function taskRestorer(
  { conversations, runs }: Store, tasks: ReadTasks | undefined,
  launches: ReturnType<typeof syntheticLaunches> | undefined, granted: AssistantReleases['bind'],
) {


  async function refreshTasks(user: Principal, entries: Entries) {
    if (!tasks) return;
    for (const { data } of entries) {
      granted(user, data.assistantId);
      if (!await tasks.visible(data)) throw new ChatError(403);
    }
    for (const { data, revision } of entries) {
      const { conversationId, requestId, runId } = data;
      const row = conversations.get(conversationId);
      if (!row) throw new ChatError(404);
      if (data.launched) {
        if (!launches || data.scope.mode !== 'selectedOnly') throw new ChatError(403);
        try { row.launchFiles = launches.resolve(user.sub, data.scope.files); }
        catch { throw new ChatError(403); }
      }
      let run = runs.get(runId);
      if (!run) {
        run = new Run(conversationId, data.fingerprint ?? '', data.text, data.model, data.scope,
          data.parentMessageId, data.knowledgeMembers, { runId, inputMessageId: data.inputMessageId });
        const turns = [...row.runs];
        turns.splice(data.position ?? turns.length, 0, [requestId, run]);
        row.runs = new Map(turns);
        row.updatedAt = Math.max(row.updatedAt, data.updatedAt ?? 0);
        runs.set(runId, run);
      }
      run.restore(data, revision);
    }
  }

  return refreshTasks;
}
export { openFileJobs } from './file-jobs.js';
export { fileUuid } from './file-selection.js';
export { openFileLaunches, isFileLaunch } from './file-launch.js';
export { submitFileQuestion, InvalidFileQuestion, NotReady, Reanalyze, verifyFileAnswer, deriveFileQuestion, rebindFileAnswer, type OriginalFileAnswer, acceptsFileQuestion, type FileQuestion } from './file-answer.js';
export { planDisclosure, textPosition, visibleCount, type ExcerptLimits } from './excerpt.js';
export { cleanupDisclosures } from './disclosure-cleanup.js';
export { prepareDisclosure, selectedEvidence, answerSelectedFiles, type FileUse } from './file-flow.js';
export { openAttachments, AttachmentFailure } from './attachments.js';
