import { randomUUID } from 'node:crypto';
import type postgres from 'postgres';
import type { DerivedQuestion, FileQuestion } from './file-answer.js';

type Realm = { tenant: string; assistantId: string };
type Query = postgres.Sql | postgres.TransactionSql;
type Receipt = { runId: string; inputMessageId: string };

// 空快照只属于在线执行。旧记录没有租约或外发凭据时保守收尾，禁止当成可重发。
export async function expireOnline(sql: Query, { tenant, assistantId }: Realm, now: Date,
  actor?: string, conversation?: string) {
  await sql`UPDATE assistant.file_runs r SET updated_at=now(), sources='[]',
    snapshot=jsonb_build_object('runId',run,'inputMessageId',input,'state','Failed',
                               'sequence','1','reason','unavailable','segments','[]'::jsonb)
    FROM assistant.file_launches l
    WHERE r.conversation=l.conversation AND l.tenant=${tenant} AND l.assistant=${assistantId}
      AND (${actor ?? null}::uuid IS NULL OR l.actor=${actor ?? null})
      AND (${conversation ?? null}::uuid IS NULL OR l.conversation=${conversation ?? null})
      AND r.snapshot IS NULL AND (r.deadline IS NULL OR r.deadline<=${now})`;
}

export async function claimFileRun(tx: postgres.TransactionSql, realm: Realm, actor: string, conversation: string,
  question: FileQuestion | DerivedQuestion, now: Date, waiting: boolean) {
  await expireOnline(tx, realm, now, actor, conversation);
  const { tenant, assistantId } = realm;
  const runId = randomUUID();
  const inputMessageId = question.intent === 'ask' ? randomUUID() : question.inputMessageId;
  const snapshot = waiting
    ? { runId, inputMessageId, state: 'WaitingForTask', sequence: '1', segments: [] as string[], stage: 'parse' }
    : null;
  const inserted = await tx`INSERT INTO assistant.file_runs
    (conversation,run,request,input,question,snapshot,sources,deadline,model_sent)
    SELECT conversation,${runId},${question.requestId},${inputMessageId},${tx.json(question)},
      ${snapshot ? tx.json(snapshot) : null}::jsonb,'[]',${waiting ? null : new Date(now.getTime() + 300000)},false
    FROM assistant.file_launches WHERE tenant=${tenant} AND actor=${actor} AND conversation=${conversation}
      AND assistant=${assistantId} AND NOT deleted AND items=${tx.json(question.scope.files)} FOR SHARE
    ON CONFLICT (conversation,request) DO NOTHING`;
  if (inserted.count) return { created: true, receipt: { runId, inputMessageId } } as const;
  const [prior] = await tx<Receipt[]>`
    SELECT run AS "runId", input AS "inputMessageId" FROM assistant.file_runs r
    JOIN assistant.file_launches l USING(conversation) WHERE conversation=${conversation}
    AND l.tenant=${tenant} AND l.actor=${actor} AND l.assistant=${assistantId} AND NOT l.deleted
    AND r.request=${question.requestId} AND r.question=${tx.json(question)} AND r.snapshot IS NOT NULL`;
  return { created: false, receipt: prior ?? null } as const;
}
