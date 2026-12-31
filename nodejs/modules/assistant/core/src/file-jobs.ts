import { fileUuid, validSelection, type Version } from './file-selection.js';
import { randomUUID } from 'node:crypto';
import { fileRecovery } from './file-recovery.js';
import postgres from 'postgres';

type Input = Readonly<{ runId: string; selection: readonly Version[] }>;
type Relation = Readonly<{ taskId: string; actor: string; proof: string }>;
type Submit = (taskId: string, token: string) => Promise<Relation | null>;

export function openFileJobs(url: string) {
  const sql = postgres(url, { max: 4, onnotice() {}, connect_timeout: 5 });

  async function submit(input: Input, token: string, authorize: Submit) {
    const { runId, selection } = structuredClone(input);
    if (!fileUuid(runId) || !validSelection(selection)) return null;
    const taskId = randomUUID();
    const accepted = await authorize(taskId, token);
    if (!accepted || accepted.taskId !== taskId || !fileUuid(accepted.actor) || !accepted.proof || accepted.proof === token) return null;
    await sql`INSERT INTO assistant.file_jobs (id, actor, proof, run_id, selection)
      VALUES (${taskId}, ${accepted.actor}, ${accepted.proof}, ${runId}, ${sql.json([...selection])})`;
    return { taskId };
  }

  async function migrate() {
    await sql.begin(async tx => {
      await tx`SELECT pg_advisory_xact_lock(141401)`;
      await tx`CREATE SCHEMA IF NOT EXISTS assistant`;
      await tx`CREATE TABLE IF NOT EXISTS assistant.file_jobs (
        id uuid PRIMARY KEY, actor uuid NOT NULL, proof text, run_id uuid NOT NULL UNIQUE,
        selection jsonb NOT NULL, cancelled boolean NOT NULL DEFAULT false,
        lease uuid, expires timestamptz, verification jsonb, results jsonb
      )`;
      await tx`ALTER TABLE assistant.file_jobs ADD COLUMN IF NOT EXISTS answer boolean NOT NULL DEFAULT false,
        ADD COLUMN IF NOT EXISTS acknowledged boolean NOT NULL DEFAULT false,
        ADD COLUMN IF NOT EXISTS model_sent boolean NOT NULL DEFAULT false,
        ADD COLUMN IF NOT EXISTS steering jsonb NOT NULL DEFAULT '[]',
        ADD COLUMN IF NOT EXISTS cancellation uuid, ADD COLUMN IF NOT EXISTS command uuid`;
      await tx`REVOKE ALL ON assistant.file_jobs FROM PUBLIC`;
    });
  }

  async function pending() {
    return sql<{ taskId: string }[]>`SELECT id AS "taskId" FROM assistant.file_jobs
      WHERE NOT answer AND NOT cancelled AND results IS NULL AND (lease IS NULL OR expires <= now()) ORDER BY id LIMIT 100`;
  }

  async function cancel(taskId: string, actor: string) {
    if (!fileUuid(taskId) || !fileUuid(actor)) return false;
    const changed = await sql`UPDATE assistant.file_jobs SET cancelled=true, proof=NULL, verification=NULL, lease=NULL
      WHERE id=${taskId} AND actor=${actor} AND NOT answer AND results IS NULL`;
    return changed.count === 1;
  }

  // Called only by the machine-authorized verification endpoint. Compare the entire registered request.
  async function verify(taskId: string, body: unknown) {
    if (!fileUuid(taskId) || !body) return false;
    const found = await sql`SELECT 1 FROM assistant.file_jobs WHERE id=${taskId} AND NOT cancelled
      AND lease IS NOT NULL AND expires > now() AND verification=${sql.json(JSON.parse(JSON.stringify(body)))}`;
    return found.length === 1;
  }

  async function run(message: { taskId: string }, worker: {
    clientId: string; targetRevision: string;
    admit(task: Relation, signal: AbortSignal): Promise<Pick<Relation, 'taskId' | 'actor'> | null>;
    process(request: Relation & { selection: readonly Version[]; callId: string }, version: Version,
      signal: AbortSignal): Promise<string | null>;
  }, signal = AbortSignal.timeout(300000)) {
    if (!message || !fileUuid(message.taskId) || Object.keys(message).length !== 1 ||
        !worker.clientId || !worker.targetRevision) return false;
    const { taskId } = message;
    const lease = randomUUID();
    const [row] = await sql<{ actor: string; proof: string; selection: Version[] }[]>`
      UPDATE assistant.file_jobs SET lease=${lease}, expires=now()+interval '1 minute', verification=NULL
      WHERE id=${taskId} AND NOT cancelled AND NOT answer AND results IS NULL AND (lease IS NULL OR expires<=now())
      RETURNING actor, proof, selection`;
    if (!row) return false;
    try {
      const { actor, proof, selection } = row;
      if (!validSelection(selection) || !proof) return false;
      const accepted = await worker.admit({ taskId, actor, proof }, signal);
      if (accepted?.actor !== actor || accepted.taskId !== taskId) return false;
      const results: string[] = [];
      for (const version of selection) {
        signal.throwIfAborted();
        const callId = randomUUID();
        const api = 'FileRead.Content';
        const body = {
          actorId: actor, clientId: worker.clientId,
          target: { application: 'File', api, operation: api, revision: worker.targetRevision },
          call: { taskId, callId, ...version, purpose: 'qa', requireCurrent: false },
        };
        const registered = await sql`UPDATE assistant.file_jobs SET verification=${sql.json(body)},
          expires=now()+interval '1 minute' WHERE id=${taskId} AND lease=${lease} AND NOT cancelled AND expires>now()`;
        if (!registered.count) return false;
        const value = await worker.process({ actor, proof, taskId, callId, selection: structuredClone(selection) },
          version, AbortSignal.any([signal, AbortSignal.timeout(50000)]));
        const cleared = await sql`UPDATE assistant.file_jobs SET verification=NULL
          WHERE id=${taskId} AND lease=${lease} AND NOT cancelled AND expires>now()`;
        if (!cleared.count || value === null || signal.aborted) return false;
        results.push(value);
      }
      const updated = await sql`UPDATE assistant.file_jobs SET results=${sql.json(results)}, lease=NULL, proof=NULL
        WHERE id=${taskId} AND lease=${lease} AND NOT cancelled AND expires>now()`;
      return updated.count === 1;
    } finally {
      await sql`UPDATE assistant.file_jobs SET lease=NULL, verification=NULL WHERE id=${taskId} AND lease=${lease}`;
    }
  }

  // The host supplies the current authenticated actor and performs a fresh online check for each dependency.
  async function result(taskId: string, actor: string, check: (version: Version) => Promise<boolean>) {
    if (!fileUuid(taskId) || !fileUuid(actor)) return null;
    const [row] = await sql<{ selection: Version[]; run_id: string }[]>`SELECT selection, run_id FROM assistant.file_jobs
      WHERE id=${taskId} AND actor=${actor} AND NOT answer AND NOT cancelled AND results IS NOT NULL`;
    if (!row || !validSelection(row.selection)) return null;
    for (const version of row.selection) if (await check(version) !== true) return null;
    const [value] = await sql<{ results: string[] }[]>`SELECT results FROM assistant.file_jobs
      WHERE id=${taskId} AND actor=${actor} AND run_id=${row.run_id} AND NOT cancelled`;
    return value ? { runId: row.run_id, results: value.results } : null;
  }

  return { ...fileRecovery(sql), submit, run, verify, pending, cancel, result, migrate, close: () => sql.end() };
}
