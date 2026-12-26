import { randomUUID } from 'node:crypto';
import type postgres from 'postgres';
import type { FileQuestion, verifyFileAnswer } from './file-answer.js';
import { revisedQuestion } from './run.js';
import { fileUuid } from './file-launch.js';

type Realm = { tenant: string; assistantId: string };
type Relation = { actor: string; taskId: string; proof: string };

type Version = FileQuestion['scope']['files'][number];
type FileCall = Relation & { requireCurrent: boolean; callId: string; selection: Version[] };
type Result = ReturnType<typeof verifyFileAnswer> | 'processing' | 'unsupported' | 'revoked' | 'unavailable' | null;
type Worker = {
  clientId: string; targetRevision: string;
  admit(task: Relation, signal: AbortSignal): Promise<Omit<Relation, 'proof'> | null>;
  execute(context: Relation & {
    question: FileQuestion; runId: string; signal: AbortSignal;
    reserveModel(): Promise<void>;
    active(): Promise<void>;
    call<T>(op: 'Content' | 'Check' | 'Metadata', item: Version, send: (call: FileCall) => Promise<T>): Promise<T>;
  }): Promise<Result>;
};

export function fileRecovery(sql: postgres.Sql) {
  async function wait({ tenant, assistantId }: Realm, actor: string, conversation: string,
    question: FileQuestion, accept: (taskId: string) => Promise<Relation | null>) {
    const runId = randomUUID(), inputMessageId = randomUUID(), taskId = randomUUID();
    const task = await accept(taskId);
    if (task?.actor !== actor || task.taskId !== taskId || !task.proof) return null;
    const snapshot = { runId, inputMessageId, state: 'WaitingForTask', sequence: '1', segments: [] as string[], stage: 'parse' };
    const selection = question.scope.files;
    return sql.begin(async tx => {
      const claim = await tx`INSERT INTO assistant.file_runs (conversation,run,request,input,question,snapshot,sources)
        SELECT conversation,${runId},${question.requestId},${inputMessageId},${tx.json(question)},${tx.json(snapshot)},'[]'
        FROM assistant.file_launches WHERE tenant=${tenant} AND actor=${actor} AND conversation=${conversation}
          AND assistant=${assistantId} AND NOT deleted AND items=${tx.json(selection)} FOR SHARE
        ON CONFLICT (conversation,request) DO NOTHING`;
      if (!claim.count) {
        const [old] = await tx<{runId: string; inputMessageId: string}[]>`
          SELECT run AS "runId", input AS "inputMessageId" FROM assistant.file_runs r
          JOIN assistant.file_launches l USING(conversation) WHERE conversation=${conversation}
          AND l.tenant=${tenant} AND l.actor=${actor} AND l.assistant=${assistantId} AND NOT l.deleted
          AND r.request=${question.requestId} AND r.question=${tx.json(question)} AND r.snapshot IS NOT NULL`;
        return old ?? null;
      }
      await tx`INSERT INTO assistant.file_jobs(id,actor,proof,run_id,selection,answer)
        VALUES(${taskId},${actor},${task.proof},${runId},${tx.json(selection)},true)`;
      return { runId, inputMessageId };
    });
  }

  async function pendingAnswers({ tenant, assistantId }: Realm) {
    return sql<{ taskId: string }[]>`SELECT id AS "taskId" FROM assistant.file_jobs j
      JOIN assistant.file_runs r ON j.run_id=r.run JOIN assistant.file_launches l USING(conversation)
      WHERE j.answer AND NOT cancelled AND results IS NULL AND (lease IS NULL OR j.expires <= now())
        AND l.tenant=${tenant} AND l.assistant=${assistantId} AND NOT l.deleted ORDER BY j.expires NULLS FIRST, ordinal LIMIT 100`;
  }

  async function steerAnswer({ tenant, assistantId }: Realm, actor: string, runId: string, request: string, text: string) {
    if (!fileUuid(request) || typeof text !== 'string' || !text.trim() || text.includes('\0') || text.length > 8000) return null;
    type Command = { request: string; commandId: string; text: string };
    return sql.begin(async tx => {
      const [row] = await tx<{ steering: Command[]; original: string; waiting: boolean }[]>`
        SELECT j.steering,r.question->>'text' AS original,
          NOT j.cancelled AND NOT j.model_sent AND j.results IS NULL AND r.snapshot->>'state'='WaitingForTask' AS waiting
        FROM assistant.file_jobs j JOIN assistant.file_runs r ON r.run=j.run_id
        JOIN assistant.file_launches l USING(conversation)
        WHERE j.actor=${actor} AND j.answer AND j.run_id=${runId} AND l.actor=j.actor AND l.tenant=${tenant}
          AND l.assistant=${assistantId} AND NOT l.deleted AND l.items=j.selection FOR UPDATE OF j`;
      if (!row) return null;
      const prior = row.steering.find(c => c.request === request);
      if (prior) return prior.text === text ? { commandId: prior.commandId } : null;
      if (!row.waiting) return null;
      const commandId = randomUUID();
      const commands = [...row.steering, { request, text, commandId }];
      const effective = revisedQuestion(row.original, commands.map(c => c.text));
      if (effective.length > 8000) return null;
      // 原提问保留用于幂等匹配。旧租约不能再预留模型请求或提交终态。
      await tx`UPDATE assistant.file_jobs SET steering=${tx.json(commands)},lease=NULL,verification=NULL
        WHERE run_id=${runId}`;
      await tx`UPDATE assistant.file_runs SET updated_at=now(), effective_text=${effective} WHERE run=${runId}`;
      return { commandId };
    });
  }

  async function cancelAnswer({ tenant, assistantId }: Realm, actor: string, runId: string, request: string) {
    if (!fileUuid(request)) return null;
    return sql.begin(async tx => {
      const [row] = await tx<{ cancelled: boolean; cancellation: string; command: string }[]>`
        SELECT cancelled,cancellation,command FROM assistant.file_jobs j JOIN assistant.file_runs r ON r.run=j.run_id
        JOIN assistant.file_launches l USING(conversation)
        WHERE j.actor=${actor} AND j.answer AND j.run_id=${runId} AND j.results IS NULL
          AND NOT (j.steering @> ${tx.json([{ request }])}) AND l.actor=j.actor AND l.tenant=${tenant} AND l.assistant=${assistantId} AND NOT l.deleted FOR UPDATE OF j`;
      if (!row) return null;
      if (row.cancelled) return row.cancellation === request ? { commandId: row.command } : null;
      const commandId = randomUUID();
      await tx`UPDATE assistant.file_jobs SET cancelled=true,cancellation=${request},command=${commandId},
        proof=NULL,verification=NULL,lease=NULL WHERE run_id=${runId}`;
      await tx`UPDATE assistant.file_runs SET updated_at=now(), snapshot=snapshot || '{"state":"Cancelled","sequence":"2"}'::jsonb
        WHERE run=${runId}`;
      return { commandId };
    });
  }
  // 通知和补查共用唯一领取入口。资格和解析读取均在事务外，终态与证据同事务提交。
  async function wake({ tenant, assistantId }: Realm, message: { taskId: string }, worker: Worker,
    signal = AbortSignal.timeout(300000)) {
    if (!fileUuid(message?.taskId) || Object.keys(message).length !== 1) return false;
    const { taskId } = message;
    const lease = randomUUID();
    const [row] = await sql<{ actor: string; proof: string; run_id: string; input: string;
      selection: Version[]; model_sent: boolean; current: boolean }[]>`
      UPDATE assistant.file_jobs j SET lease=${lease},expires=now()+interval '1 minute',verification=NULL
      FROM assistant.file_runs r JOIN assistant.file_launches l USING(conversation)
      WHERE j.id=${taskId} AND j.run_id=r.run AND j.answer AND j.results IS NULL AND NOT j.cancelled
        AND (j.lease IS NULL OR j.expires<=now()) AND l.actor=j.actor AND l.tenant=${tenant}
        AND l.assistant=${assistantId} AND NOT l.deleted AND l.items=j.selection
        AND r.snapshot->>'state'='WaitingForTask' AND r.question->'scope'->'files'=j.selection
      RETURNING j.actor,j.proof,j.run_id,r.input,j.selection,j.model_sent,l.latest_from IS NOT NULL AS current`;
    if (!row) return false;
    const { actor, proof, run_id: runId, input: inputMessageId, selection, current: requireCurrent } = row;
    const relation = { actor, proof, taskId };
    const lostLease = Error('任务已停止');
    async function active(verification: object | null = null, reserve = false) {
      signal.throwIfAborted();
      const ok = await sql`UPDATE assistant.file_jobs SET expires=now()+interval '1 minute',
        verification=${verification ? sql.json(JSON.parse(JSON.stringify(verification))) : null},model_sent=model_sent OR ${reserve}
        WHERE id=${taskId} AND lease=${lease} AND expires>now() AND NOT cancelled AND (NOT ${reserve} OR NOT model_sent)`;
      if (!ok.count) throw lostLease;
    }
    async function call<T>(op: 'Content' | 'Check' | 'Metadata', item: Version, send: (c: FileCall) => Promise<T>) {
      if (!selection.some(v => v.fileId === item.fileId && v.versionId === item.versionId)) throw Error('版本不匹配');
      const callId = randomUUID(), api = 'FileRead.' + op;
      await active({
        actorId: actor, clientId: worker.clientId,
        target: { application: 'File', api, operation: api, revision: worker.targetRevision },
        call: { taskId, callId, ...item, purpose: 'qa', requireCurrent },
      });
      try { return await send({ ...relation, callId, selection, requireCurrent }); }
      finally { await active(); }
    }
    try {
      const admitted = await worker.admit(relation, signal);
      let result: Result = 'revoked';
      if (admitted?.actor === actor && admitted.taskId === taskId) {
        // 未知外发结果不重发。解析阶段失租可以按原要求再领。
        result = 'unavailable';
        if (!row.model_sent) {
          await active();
          const [run] = await sql<{ question: FileQuestion; effective_text: string | null }[]>`
            SELECT question,effective_text FROM assistant.file_runs WHERE run=${runId}`;
          if (!run) return false;
          if (run.effective_text) run.question.text = run.effective_text;
          result = await worker.execute({ ...relation, runId, question: run.question, signal, call,
            active, reserveModel: () => active(null, true) });
        }
      }
      if (result === null || signal.aborted) return false;
      const completed = typeof result === 'string' ? null : result;
      const segments = completed ? completed.segments : [];
      const snapshot = { runId, inputMessageId, sequence: String(segments.length + 2), segments,
        ...(completed ? { state: 'Completed', outputMessageId: randomUUID() } : { state: 'Failed', reason: result }) };
      return await sql.begin(async tx => {
        const done = await tx`UPDATE assistant.file_jobs SET proof=NULL,verification=NULL,lease=NULL,results='[]'
          WHERE id=${taskId} AND lease=${lease} AND expires>now() AND NOT cancelled`;
        if (!done.count) return false;
        await tx`UPDATE assistant.file_runs SET updated_at=now(), snapshot=${tx.json(JSON.parse(JSON.stringify(snapshot)))},
          sources=${tx.json(JSON.parse(JSON.stringify(completed ? completed.sources : [])))} WHERE run=${runId}`;
        return true;
      });
    } catch (error) {
      if (error === lostLease) return false;
      throw error;
    } finally {
      await sql`UPDATE assistant.file_jobs SET lease=NULL,verification=NULL WHERE id=${taskId} AND lease=${lease}`;
    }
  }
  async function notifications({ tenant, assistantId }: Realm, actor: string, check: (items: Version[], requireCurrent: boolean) => Promise<boolean>) {
    const rows = await sql<{ run: string; items: Version[]; current: boolean }[]>`
      SELECT r.run,l.items,(l.latest_from IS NOT NULL AND NOT r.delivered) AS current FROM assistant.file_jobs j JOIN assistant.file_runs r ON j.run_id=r.run
      JOIN assistant.file_launches l USING(conversation)
      WHERE j.answer AND j.actor=${actor} AND l.actor=j.actor AND l.tenant=${tenant} AND l.assistant=${assistantId}
        AND NOT l.deleted AND j.selection=l.items ORDER BY r.ordinal DESC`;
    const visible = [];
    for (const row of rows) {
      if (!await check(row.items, row.current)) continue;
      const [task] = await sql`SELECT r.run AS "runId", r.conversation AS "conversationId", coalesce(r.effective_text, r.question->>'text') AS text,
        r.snapshot->>'state' AS state, r.snapshot->>'stage' AS stage, r.snapshot->>'reason' AS reason,
        r.snapshot->>'state'='Completed' AND NOT j.acknowledged AS unread, false AS retryable
        FROM assistant.file_runs r JOIN assistant.file_jobs j ON j.run_id=r.run
        JOIN assistant.file_launches l USING(conversation)
        WHERE r.run=${row.run} AND l.actor=${actor} AND l.tenant=${tenant} AND l.assistant=${assistantId} AND NOT l.deleted`;
      if (task) visible.push(Object.fromEntries(Object.entries(task).filter(([, v]) => v !== null)));
    }
    return visible;
  }

  async function acknowledge({ tenant, assistantId }: Realm, actor: string, runId: string) {
    const saved = await sql`UPDATE assistant.file_jobs j SET acknowledged=true
      FROM assistant.file_runs r JOIN assistant.file_launches l USING(conversation)
      WHERE j.answer AND j.run_id=r.run AND j.actor=${actor} AND l.actor=j.actor AND l.tenant=${tenant}
        AND l.assistant=${assistantId} AND NOT l.deleted AND r.run=${runId} AND r.snapshot->>'state'='Completed'`;
    return saved.count === 1;
  }

  return { wait, pendingAnswers, steerAnswer, cancelAnswer, wake, notifications, acknowledge };
}
