import { randomUUID } from 'node:crypto';
import { EvidenceBook } from './evidence.js';
import { ChatError } from './error.js';
import type { AssistantBinding, AssistantReleases } from './releases.js';
import postgres from 'postgres';
import { conversationHistory } from './history.js';
import type { Question, TaskProgress } from './run.js';

export interface ReadCall {
  id: string;
  fileId: string;
  versionId: string;
  toolVersion: string;
  share: string;
  stage: 'parse' | 'index';
}

export interface ReadTask extends Pick<Question, 'userId' | 'assistantId' | 'temporary' | 'text' | 'scope' | 'model' | 'runId' | 'knowledgeMembers'> {
  conversationId: string;
  inputMessageId: string;
  parentMessageId?: string;
  requestId: string;
  fingerprint?: string;
  position?: number;
  updatedAt?: number;
  launched?: boolean;
  assistantBinding?: AssistantBinding;
  modelRevision?: string;
  priorCode?: string;
  calls: ReadCall[];
}

type Result = ReadCall & { text: string };
type Reason = NonNullable<TaskProgress['reason']>;
type Status = { status: 'processing' | 'unsupported' | 'noMatch' | 'unavailable' | 'version' } | { status: 'pending' } | { status: 'ready'; versionId: string; text: string };
export interface ReadWorker {
  check(task: ReadTask & { additions: string[] }, signal: AbortSignal): Promise<{
    subject: string; allowed: boolean; remaining: number; needsInput?: boolean; permissions?: readonly string[];
  }>;
  lookup(call: ReadCall, task: ReadTask, signal: AbortSignal): Promise<Status>;
  resume(task: ReadTask & {
    results: Result[];
    additions: string[];
    assistantVersion?: number;
    prompt?: string;
    verifyLease(): Promise<void>;
    verifyAssistant?(permissions?: readonly string[]): void;
  }, signal: AbortSignal, evidence: EvidenceBook): Promise<string | { pending: true } | { draft: string; attempts?: TaskProgress['attempts'] } | { reason: 'noMatch' | 'version' | 'revoked' }>;
}

export interface ReadTasks {
  bindModel?(selection: ReadTask['model']): string;
  store: ReturnType<typeof openReadTasks>;
  plan(request: Pick<ReadTask,'userId'|'assistantId'|'temporary'|'text'|'scope'|'model'|'launched'|'knowledgeMembers'>): ReadCall[] | undefined;
  // null 仅交付已核验的定位与摘录，undefined 表示无法核验。
  preview?(source: { fileId: string; versionId: string }, parseId: string, page: number): Promise<string | null | undefined>;
  visible(task: ReadTask): Promise<boolean>;
}

interface Checkpoint extends ReadTask, TaskProgress {
  commands: { id: string; action: string; text?: string; commandId: string }[];
  results: Result[];
}
interface Row { data: Checkpoint; revision: number }

export function openReadTasks(url: string, assistants?: AssistantReleases) {
  const sql = postgres(url, { max: 4, onnotice() {}, connect_timeout: 5 });
  const history = conversationHistory(sql);
  const json = (value: unknown) => sql.json(JSON.parse(JSON.stringify(value)));

  async function migrate() {
    await sql.begin(async tx => {
      await tx`SELECT pg_advisory_xact_lock(141401)`;
      await tx`CREATE SCHEMA IF NOT EXISTS assistant`;
      await tx`CREATE TABLE IF NOT EXISTS assistant.read_tasks (
        id text PRIMARY KEY, owner text NOT NULL, acknowledged boolean NOT NULL DEFAULT false, conversation text NOT NULL,
        request text NOT NULL, data jsonb NOT NULL, revision integer NOT NULL DEFAULT 0,
        created timestamptz NOT NULL DEFAULT now(), expires timestamptz NOT NULL DEFAULT '-infinity',
        UNIQUE(conversation, request)
      )`;
      await history.migrate(tx);
      await tx`CREATE UNIQUE INDEX IF NOT EXISTS read_active ON assistant.read_tasks(conversation)
        WHERE data->>'state' IN ('WaitingForTask','WaitingForUser')`;
      await tx`CREATE TABLE IF NOT EXISTS assistant.read_jobs (
        resource jsonb PRIMARY KEY, created timestamptz NOT NULL DEFAULT now()
      )`;
    });
  }

  // share 由宿主按租户、策略和可共享范围划分。调用标识只属于等待者。
  function resource({ fileId, versionId, share, stage, toolVersion }: ReadCall) {
    return { fileId, versionId, share, stage, toolVersion };
  }

  async function jobs() {
    const rows = await sql<{ resource: Omit<ReadCall,'id'>; created: Date }[]>`
      SELECT resource, created FROM assistant.read_jobs`;
    return rows.map(row => ({ ...row.resource, created: row.created }));
  }

  async function submit(task: ReadTask) {
    const data: Checkpoint = { ...task, state: 'WaitingForTask', commands: [], additions: [], results: [] };
    if (!task.calls.length || task.calls.length > 8 || new Set(task.calls.map(c => c.id)).size !== task.calls.length ||
      task.calls.some(call => !['parse','index'].includes(call.stage) || !call.id || Object.values(resource(call))
        .some(value => typeof value !== 'string' || !value || value.length > 256))) throw new ChatError(400);
    await sql.begin(async tx => {
      await tx`INSERT INTO assistant.read_tasks(id,owner,conversation,request,data)
        VALUES (${task.runId},${task.userId},${task.conversationId},${task.requestId},${json(data)})`;
      for (const call of task.calls) {
        await tx`INSERT INTO assistant.read_jobs(resource) VALUES (${json(resource(call))}) ON CONFLICT DO NOTHING`;
      }
    });
  }

  async function restore(owner: string, id?: string): Promise<Row[]> {
    const rows = await sql<Row[]>`SELECT data,revision FROM assistant.read_tasks
      WHERE owner=${owner} ${id === undefined ? sql`` : sql`AND (conversation=${id} OR id=${id})`}
      ORDER BY created`;
    for (const { data } of rows) {
      if (data.state === 'WaitingForTask') data.stage = pending(data)?.stage;
    }
    return rows;
  }

  async function list(owner: string, visible?: ReadTasks['visible']) {
    const rows = await sql<(Row & { acknowledged: boolean })[]>`
      SELECT data, acknowledged FROM assistant.read_tasks WHERE owner=${owner} ORDER BY created DESC`;
    const allowed = [];
    for (const row of rows) {
      if (!visible || await visible(row.data)) allowed.push(row);
    }
    return allowed.map(({ data, acknowledged }) => ({
      text: data.text,
      unread: data.state === 'Completed' && !acknowledged,
      runId: data.runId, conversationId: data.conversationId, state: data.state,
      stage: data.state === 'WaitingForTask' ? pending(data)?.stage : undefined, result: data.result,
      reason: data.reason, retryable: data.reason === 'unavailable',
    }));
  }

  async function command(owner: string, id: string, requestId: string, action: 'steer' | 'cancel', text?: string) {
    return sql.begin(async tx => {
      const [row] = await tx<Row[]>`SELECT data FROM assistant.read_tasks
        WHERE id=${id} AND owner=${owner} FOR UPDATE`;
      if (!row) throw new ChatError(404);
      const { data } = row;
      const prior = data.commands.find(c => c.id === requestId);
      if (prior) {
        if (prior.action !== action || prior.text !== text) throw new ChatError(409);
        return { commandId: prior.commandId };
      }
      if (data.state !== 'WaitingForTask' && data.state !== 'WaitingForUser') throw new ChatError(409);
      if (action === 'steer') {
        if (!text?.trim() || text.length > 8000 || data.additions.length >= 32) throw new ChatError(400);
        data.additions.push(text);
        data.state = 'WaitingForTask';
      } else {
        data.state = 'Cancelled';
      }
      const commandId = randomUUID();
      data.commands.push({ id: requestId, action, text, commandId });
      // 补充和取消均令旧租约失效，不改变其他等待同一资源的执行。
      await tx`UPDATE assistant.read_tasks SET data=${json(data)},revision=revision+1,expires='-infinity'
        WHERE id=${id}`;
      return { commandId };
    });
  }

  async function reconcile(worker: ReadWorker, id: string) {
    const [row] = await sql<Row[]>`UPDATE assistant.read_tasks SET revision=revision+1,
      expires=clock_timestamp()+interval '30 seconds'
      WHERE id=${id} AND expires<=clock_timestamp() AND data->>'state'='WaitingForTask'
      RETURNING revision,data`;
    if (!row) return;
    const { data } = row;
    let revision = row.revision;
    const cancelled = new AbortController();
    const signal = AbortSignal.any([cancelled.signal, AbortSignal.timeout(25_000)]);
    // 不在调用外部端口时持锁。跨实例的命令会改变修订，过期租约同样禁止出站。
    async function verifyLease() {
      signal.throwIfAborted();
      const expected = revision;
      const live = await sql`SELECT 1 FROM assistant.read_tasks
        WHERE id=${id} AND revision=${expected} AND expires>clock_timestamp() AND data->>'state'='WaitingForTask'`;
      if (!live.count && expected === revision) cancelled.abort();
      signal.throwIfAborted();
    }
    // 只在外部操作期间检查，避免与本实例提交新修订竞争。
    async function guarded<T>(operation: () => Promise<T>) {
      await verifyLease();
      let watching = true;
      let timer: ReturnType<typeof setTimeout>;
      async function poll() {
        try { await verifyLease(); }
        catch { cancelled.abort(); }
        if (watching && !signal.aborted) timer = setTimeout(poll, 100);
      }
      timer = setTimeout(poll, 100);
      try { return await operation(); }
      finally { watching = false; clearTimeout(timer); }
    }
    async function save(release: boolean) {
      const updated = await sql`UPDATE assistant.read_tasks SET data=${json(data)},revision=revision+1,
        expires=CASE WHEN ${release} THEN '-infinity' ELSE expires END
        WHERE id=${id} AND revision=${revision} AND expires>clock_timestamp()`;
      if (updated.count !== 1) return false;
      revision++;
      return true;
    }

    async function fail(reason: Reason) {
      data.reason = reason;
      data.state = 'Failed';
      await save(true);
    }
    let actor: { sub: string; permissions: readonly string[] } | undefined;
    function boundVersion() {
      if (!actor || !data.assistantBinding || !actor.permissions.includes('Assistant.Access')) return;
      return assistants?.resolve(actor, data.assistantId, data.assistantBinding);
    }
    async function check() {
      signal.throwIfAborted();
      const permission = await worker.check(data, signal);
      signal.throwIfAborted();
      if (permission.subject !== data.userId || permission.allowed !== true) return fail('revoked');
      actor = { sub: permission.subject, permissions: permission.permissions ?? [] };
      if ((assistants || data.assistantBinding) && !boundVersion()) return fail('revoked');
      if (!Number.isFinite(permission.remaining) || permission.remaining <= 0) return fail('budget');
      if (permission.needsInput) {
        data.state = 'WaitingForUser';
        await save(true);
        return;
      }
      return true;
    }
    try {
      // 语义检索通过恢复入口查询授权索引。等待时不记录虚构结果，也不持久化检索正文。
      const search = data.scope.mode === 'knowledgeBases' && data.calls.every(call => call.stage === 'index');
      for (const call of search ? [] : data.calls) {
        if (data.results.some(result => result.id === call.id)) continue;
        if (!await check()) return;
        const result = await guarded(() => worker.lookup(call, data, signal));
        if (result.status === 'pending') continue;
        if (result.status !== 'ready') {
          return fail(['noMatch', 'processing', 'unsupported', 'version'].includes(result.status) ? result.status : 'unavailable');
        }
        if (result.versionId !== call.versionId) return fail('version');
        if (typeof result.text !== 'string' || result.text.length > 16000) return fail('processing');
        data.results.push({ ...call, text: result.text });
        if (!await save(false)) return;
      }
      if (search || !pending(data)) {
        if (!await check() || !await save(false)) return;
        if (!search) data.results = data.calls.map(call => data.results.find(r => r.id === call.id)!);
        const book = new EvidenceBook(id, data.scope.mode === 'selectedOnly' ? data.scope.files : data.knowledgeMembers ?? []);
        const version = boundVersion();
        if ((assistants || data.assistantBinding) && !version) return fail('revoked');
        const verifyAssistant = version ? (permissions: readonly string[] = []) => {
          if (!data.assistantBinding || !assistants?.resolve({ sub: data.userId, permissions }, data.assistantId, data.assistantBinding)) {
            throw new ChatError(403);
          }
        } : undefined;
        const answer = await guarded(() => worker.resume({ ...data, ...version, verifyAssistant, verifyLease }, signal, book));
        if (!await check()) return;
        let result: string;
        let publication: TaskProgress['publication'];
        if (typeof answer === 'string') {
          if (data.launched || data.knowledgeMembers) return fail('processing');
          result = answer;
        } else {
          if ('pending' in answer) {
            await save(true);
            return;
          }
          if ('reason' in answer) return fail(answer.reason);
          data.attempts = answer.attempts;
          publication = book.verifyForStorage(answer.draft);
          result = publication.claims.map(c => c.text).join('\n');
        }
        if (!result || result.length > 8000) return fail('processing');
        data.publication = publication;
        data.result = result;
        data.outputMessageId = randomUUID();
        data.state = 'Completed';
      }
    } catch {
      return fail('unavailable');
    }
    await save(true);
  }

  async function ack(owner: string, id: string) {
    const updated = await sql`UPDATE assistant.read_tasks SET acknowledged=true
      WHERE owner=${owner} AND id=${id} AND data->>'state'='Completed'`;
    if (!updated.count) throw new ChatError(404);
  }

  // 通知只用来唤醒对账。漏信和过期租约由 Worker 扫描补偿。
  async function notify(worker: ReadWorker, call?: ReadCall | Pick<ReadCall, 'share' | 'stage' | 'toolVersion'>) {
    const match = call ? ['fileId' in call ? resource(call) : call] : [];
    const rows = await sql<{ id: string }[]>`SELECT id FROM assistant.read_tasks
      WHERE expires<=clock_timestamp() AND data->>'state'='WaitingForTask'
      AND data->'calls' @> ${json(match)} ORDER BY revision,created LIMIT 50`;
    for (const { id } of rows) await reconcile(worker, id);
  }

  return { history, uses: (directory?: AssistantReleases) => directory === assistants, restore, command, jobs, ack, notify, submit, list, migrate, reconcile, close: () => sql.end() };
}

function pending(data: Checkpoint) {
  return data.calls.find(call => !data.results.some(result => result.id === call.id));
}
