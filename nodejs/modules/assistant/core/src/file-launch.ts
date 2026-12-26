import { randomUUID } from 'node:crypto';
import { disclosureLedger, fileExcerpts, migrateDisclosures } from './disclosure.js';
import { summarizeTurns } from './library.js';
import postgres from 'postgres';
import type { DerivedQuestion, FileQuestion, verifyFileAnswer } from './file-answer.js';

type Answer = ReturnType<typeof verifyFileAnswer>;
type Snapshot = {
  runId: string; inputMessageId: string; outputMessageId?: string;
  state: 'Completed' | 'Failed' | 'Cancelled' | 'WaitingForTask'; stage?: 'parse'; reason?: string; sequence: string; segments: Answer['segments'];
};
type Turn = Snapshot & Pick<FileQuestion, 'text' | 'scope' | 'parentMessageId'>;


type Version = { fileId: string; versionId: string };
type Launch = { requestId: string; assistantId: string; items: Version[] };
type Metadata = (item: Version) => Promise<Version & { fileName: string; version: number; type: string } | null>;
type Row = { latest: boolean; items: Version[]; conversation: string | null; temporary: boolean | null; expires: Date };

export function fileUuid(value: unknown): value is string {
  return typeof value === 'string' && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(value)
    && value !== '00000000-0000-0000-0000-000000000000';
}

export function isFileLaunch(body: unknown): body is Launch {
  const data = body as Launch;
  return Boolean(data && Object.keys(data).length === 3 && fileUuid(data.requestId) &&
    typeof data.assistantId === 'string' && data.assistantId.trim() && Array.isArray(data.items) &&
    data.items.length >= 1 && data.items.length <= 10 &&
    data.items.every(x => x && Object.keys(x).length === 2 && fileUuid(x.fileId) && fileUuid(x.versionId)) &&
    new Set(data.items.map(x => x.fileId + '/' + x.versionId)).size === data.items.length);
}

// One restricted binding is also the empty conversation. Personal routes never query this table.
export function openFileLaunches(database: string, config: { tenant: string; assistantId: string }, clock = Date.now) {
  const { tenant, assistantId } = config;
  if (!tenant.trim() || !assistantId.trim() || !database) throw Error('缺少启动配置');
  const sql = postgres(database, { max: 4, onnotice() {}, connect_timeout: 5 });
  async function migrate() {
    await sql.begin(async tx => {
      await tx`SELECT pg_advisory_xact_lock(141401)`;
      await tx`CREATE SCHEMA IF NOT EXISTS assistant`;
      await tx`CREATE TABLE IF NOT EXISTS assistant.file_launches (
        launch uuid PRIMARY KEY, tenant text NOT NULL, actor uuid NOT NULL,
        source text NOT NULL, target text NOT NULL, assistant text NOT NULL,
        request uuid NOT NULL, items jsonb NOT NULL, expires timestamptz NOT NULL,
        conversation uuid UNIQUE, temporary boolean, deleted boolean NOT NULL DEFAULT false,
        UNIQUE (tenant, actor, source, request),
        CHECK ((conversation IS NULL) = (temporary IS NULL)))`;
      await tx`CREATE TABLE IF NOT EXISTS assistant.file_runs (
        ordinal bigserial, conversation uuid NOT NULL REFERENCES assistant.file_launches(conversation),
        run uuid PRIMARY KEY, request text NOT NULL, input uuid NOT NULL, question jsonb NOT NULL,
        snapshot jsonb, sources jsonb, UNIQUE(conversation, request))`;
      await tx`ALTER TABLE assistant.file_launches ADD COLUMN IF NOT EXISTS latest_from uuid,
        ADD COLUMN IF NOT EXISTS latest_request uuid`;
      await tx`CREATE UNIQUE INDEX IF NOT EXISTS file_latest_request
        ON assistant.file_launches (tenant,actor,latest_from,latest_request)`;
      await tx`ALTER TABLE assistant.file_runs ADD COLUMN IF NOT EXISTS delivered boolean NOT NULL DEFAULT false`;
      await tx`ALTER TABLE assistant.file_runs ADD COLUMN IF NOT EXISTS updated_at timestamptz`;
      await tx`ALTER TABLE assistant.file_runs ALTER COLUMN updated_at SET DEFAULT now()`;
      await tx`ALTER TABLE assistant.file_runs ADD COLUMN IF NOT EXISTS effective_text text`;
      await migrateDisclosures(tx);
      await tx`REVOKE ALL ON assistant.file_launches, assistant.file_runs FROM PUBLIC`;
    });
  }
  async function issue(actor: string, data: Launch) {
    if (!fileUuid(actor) || !isFileLaunch(data) || data.assistantId !== assistantId) return null;
    const [saved] = await sql<{launch: string; expires: Date}[]>`
      INSERT INTO assistant.file_launches AS old
        (launch,tenant,actor,source,target,assistant,request,items,expires)
      VALUES (${randomUUID()},${tenant},${actor},'File','Assistant',${assistantId},${data.requestId},${sql.json(data.items)},${new Date(clock()+120000)})
      ON CONFLICT (tenant,actor,source,request) DO UPDATE SET request=old.request
        WHERE NOT old.deleted AND old.target=excluded.target AND old.assistant=excluded.assistant AND old.items=excluded.items
      RETURNING launch, expires`;
    return saved ? { launchId: saved.launch, expiresAt: saved.expires.toISOString() } : null;
  }
  async function latest(actor: string, original: string, request: string, item: Version) {
    if (![actor, original, request, item.fileId, item.versionId].every(fileUuid)) return null;
    const { fileId, versionId } = item;
    const [created] = await sql<{conversationId: string}[]>`
      INSERT INTO assistant.file_launches AS old
        (launch,tenant,actor,source,target,assistant,request,items,expires,conversation,temporary,latest_from,latest_request)
      SELECT ${randomUUID()},tenant,actor,source,target,assistant,${randomUUID()},${sql.json([{ fileId, versionId }])},
        now(),${randomUUID()},temporary,conversation,${request}
      FROM assistant.file_launches WHERE tenant=${tenant} AND actor=${actor} AND assistant=${assistantId}
        AND source='File' AND target='Assistant' AND conversation=${original} AND NOT deleted
        AND items @> ${sql.json([{ fileId }])} FOR SHARE
      ON CONFLICT (tenant,actor,latest_from,latest_request) DO UPDATE SET request=old.request
        WHERE NOT old.deleted AND old.assistant=excluded.assistant AND old.items=excluded.items
      RETURNING conversation AS "conversationId"`;
    return created ?? null;
  }
  async function load(actor: string, id: string, byLaunch: boolean, metadata: Metadata) {
    if (!fileUuid(actor) || !fileUuid(id)) return null;
    const [row] = await sql<Row[]>`
      SELECT items, conversation, temporary, expires,latest_from IS NOT NULL AS latest FROM assistant.file_launches
      WHERE ${sql(byLaunch ? 'launch' : 'conversation')}=${id} AND tenant=${tenant} AND actor=${actor} AND NOT deleted
        AND source='File' AND target='Assistant' AND assistant=${assistantId} AND (${!byLaunch} OR latest_from IS NULL)`;
    if (!row || !row.conversation && row.expires.getTime() <= clock() ||
        !isFileLaunch({ requestId: id, assistantId, items: row.items })) return null;
    const files = [];
    for (const item of row.items) {
      const detail = await metadata({ ...item });
      if (!detail || detail.fileId !== item.fileId || detail.versionId !== item.versionId) return null;
      files.push(detail);
    }
    return { ...row, files };
  }
  async function redeem(actor: string, id: string, temporary: boolean, metadata: Metadata) {
    const row = await load(actor, id, true, metadata);
    if (!row || typeof temporary !== 'boolean') return null;
    // Recheck the deadline after remote reads. PostgreSQL serializes racing tabs on this immutable binding.
    return sql.begin(async tx => {
      const [locked] = await tx<Row[]>`
        SELECT temporary, conversation, expires FROM assistant.file_launches
        WHERE launch=${id} AND tenant=${tenant} AND actor=${actor} AND NOT deleted
          AND source='File' AND target='Assistant' AND assistant=${assistantId} AND items=${tx.json(row.items)} FOR UPDATE`;
      if (!locked) return null;
      if (locked.conversation) return temporary === locked.temporary ? { conversationId: locked.conversation } : null;
      if (locked.expires.getTime() <= clock()) return null;
      const conversationId = randomUUID();
      await tx`UPDATE assistant.file_launches SET conversation=${conversationId}, temporary=${temporary} WHERE launch=${id}`;
      return { conversationId };
    });
  }
  async function read(actor: string, conversationId: string, metadata: Metadata,
    latest?: (undelivered: string[]) => void) {
    const row = await load(actor, conversationId, false, metadata);
    if (!row) return null;
    const turns = await sql<(Turn & { delivered?: boolean })[]>`
      SELECT delivered,snapshot->>'runId' AS "runId", snapshot->>'inputMessageId' AS "inputMessageId",
        snapshot->>'outputMessageId' AS "outputMessageId", snapshot->>'state' AS state,
        snapshot->>'stage' AS stage, snapshot->>'reason' AS reason, snapshot->>'sequence' AS sequence, snapshot->'segments' AS segments,
        coalesce(effective_text, question->>'text') AS text, question->'scope' AS scope, question->>'parentMessageId' AS "parentMessageId"
      FROM assistant.file_runs WHERE conversation=${conversationId} AND snapshot IS NOT NULL ORDER BY ordinal`;
    if (row.latest) latest?.(turns.filter(turn => !turn.delivered && turn.state !== 'Cancelled').map(turn => turn.runId));
    for (const turn of turns) {
      delete turn.delivered;
      if (!turn.parentMessageId) delete turn.parentMessageId;
      if (!turn.outputMessageId) delete turn.outputMessageId;
      if (!turn.stage) delete turn.stage;
      if (!turn.reason) delete turn.reason;
    }
    return { conversationId, assistantId, temporary: row.temporary, mode: 'selectedOnly', launchFiles: row.files, turns };
  }

  async function search(actor: string, query: string, visible: (items: Version[]) => Promise<boolean>) {
    if (!fileUuid(actor)) return [];
    const bindings = await sql<{ conversation: string; items: Version[] }[]>`
      SELECT conversation, items FROM assistant.file_launches WHERE tenant=${tenant} AND actor=${actor}
        AND assistant=${assistantId} AND source='File' AND target='Assistant' AND NOT temporary AND NOT deleted`;
    // Every turn, including a derived answer, has the same immutable selection as its launch.
    // Check it before reading titles, snippets or ordering keys. Never search evidence or excerpts.
    const allowed: string[] = [];
    for (const { conversation, items } of bindings) {
      if (isFileLaunch({ requestId: conversation, assistantId, items }) && await visible(items)) allowed.push(conversation);
    }
    if (!allowed.length) return [];
    type Hit = Pick<Turn, 'runId' | 'outputMessageId' | 'parentMessageId' | 'text' | 'segments'>;
    const rows = await sql<{ conversationId: string; updated: Date; turns: Hit[] }[]>`
      SELECT conversation AS "conversationId", max(coalesce(updated_at, expires - interval '120 seconds')) AS updated,
        jsonb_agg(jsonb_build_object('runId', run, 'text', coalesce(effective_text, question->>'text'),
          'outputMessageId', snapshot->>'outputMessageId', 'parentMessageId', question->>'parentMessageId',
          'segments', snapshot->'segments') ORDER BY ordinal) AS turns
      FROM assistant.file_launches JOIN assistant.file_runs USING(conversation)
      WHERE conversation IN ${sql(allowed)} AND tenant=${tenant} AND actor=${actor} AND assistant=${assistantId}
        AND NOT deleted AND NOT temporary AND snapshot IS NOT NULL
        AND (latest_from IS NULL OR delivered)
      GROUP BY conversation HAVING bool_and((question->'scope'->'files' = items) IS TRUE)
      ORDER BY updated DESC, conversation`;
    const keyword = query.trim().toLowerCase();
    return rows.flatMap(({ conversationId, updated, turns }) =>
      summarizeTurns({ conversationId, updatedAt: updated.getTime() }, turns, keyword) ?? []);
  }

  // Claim before model output, with no open transaction while invoking a remote dependency.
  async function answer(actor: string, conversation: string, question: FileQuestion | DerivedQuestion,
    execute: (runId: string) => Promise<Answer>) {
    const runId = randomUUID();
    const inputMessageId = question.intent === 'ask' ? randomUUID() : question.inputMessageId;
    const claim = await sql`INSERT INTO assistant.file_runs (conversation,run,request,input,question)
      SELECT conversation,${runId},${question.requestId},${inputMessageId},${sql.json(question)}
      FROM assistant.file_launches WHERE tenant=${tenant} AND actor=${actor} AND conversation=${conversation}
        AND assistant=${assistantId} AND NOT deleted AND items=${sql.json(question.scope.files)} FOR SHARE
      ON CONFLICT (conversation,request) DO NOTHING`;
    if (!claim.count) {
      const [old] = await sql<{runId: string; inputMessageId: string}[]>`
        SELECT run AS "runId", input AS "inputMessageId" FROM assistant.file_runs r
        JOIN assistant.file_launches l USING(conversation) WHERE conversation=${conversation}
        AND l.tenant=${tenant} AND l.actor=${actor} AND l.assistant=${assistantId} AND NOT l.deleted
        AND r.request=${question.requestId} AND r.question=${sql.json(question)} AND r.snapshot IS NOT NULL`;
      return old ?? null;
    }
    try {
      const { segments, sources } = await execute(runId);
      const snapshot: Snapshot = { runId, inputMessageId, outputMessageId: randomUUID(),
        state: 'Completed', segments, sequence: String(segments.length + 1) };
      const result = await sql`UPDATE assistant.file_runs SET updated_at=now(), snapshot=${sql.json(JSON.parse(JSON.stringify(snapshot)))},
        sources=${sql.json(JSON.parse(JSON.stringify(sources)))} WHERE run=${runId} AND snapshot IS NULL`;
      return result.count ? { runId, inputMessageId } : null;
    } catch (error) {
      await sql`DELETE FROM assistant.file_runs WHERE run=${runId} AND snapshot IS NULL`;
      throw error;
    }
  }

  async function delivered(actor: string, runs: string[]) {
    if (!runs.length) return;
    await sql`UPDATE assistant.file_runs r SET delivered=true FROM assistant.file_launches l
      WHERE r.conversation=l.conversation AND l.latest_from IS NOT NULL AND l.tenant=${tenant}
        AND l.actor=${actor} AND l.assistant=${assistantId} AND NOT l.deleted
        AND r.run=ANY(${sql.array(runs)}::uuid[]) AND NOT r.delivered AND r.snapshot->>'state'='Completed'`;
  }
  async function run(actor: string, runId: string) {
    const [saved] = await sql<{ snapshot: Snapshot; sources: Answer['sources']; items: Version[]; requireCurrent: boolean }[]>`
      SELECT snapshot,sources,items,(latest_from IS NOT NULL AND NOT delivered) AS "requireCurrent"
      FROM assistant.file_runs JOIN assistant.file_launches USING(conversation)
      WHERE run=${runId} AND snapshot IS NOT NULL AND tenant=${tenant} AND actor=${actor}
        AND assistant=${assistantId} AND NOT deleted AND source='File' AND target='Assistant'`;
    return saved;
  }
  async function remove(actor: string, conversation: string, metadata: Metadata) {
    const row = await load(actor, conversation, false, metadata);
    if (!row) return false;
    return sql.begin(async tx => {
      // Claims share-lock the launch before inserting. Re-read active runs after obtaining the exclusive lock.
      const [launch] = await tx`SELECT launch FROM assistant.file_launches
        WHERE conversation=${conversation} AND tenant=${tenant} AND actor=${actor} AND assistant=${assistantId}
          AND source='File' AND target='Assistant' AND NOT deleted AND items=${tx.json(row.items)} FOR UPDATE`;
      if (!launch) return false;
      const [active] = await tx`SELECT 1 FROM assistant.file_runs WHERE conversation=${conversation}
        AND coalesce(snapshot->>'state','') NOT IN ('Completed','Cancelled','Failed') LIMIT 1`;
      if (active) return 'busy' as const;
      await tx`UPDATE assistant.file_launches SET deleted=true WHERE launch=${launch.launch}`;
      return true;
    });
  }
  return { tenant, assistantId, search, remove, excerpts: fileExcerpts(sql, tenant, assistantId), reserve: disclosureLedger(sql, tenant), issue, latest, delivered, redeem, read, answer, run, migrate, close: () => sql.end() };
}
