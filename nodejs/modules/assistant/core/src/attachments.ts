import postgres from 'postgres';
import { createHash, randomUUID } from 'node:crypto';
import { isDeepStrictEqual } from 'node:util';
import type { verifyFileAnswer } from './file-answer.js';
import { disclosureLedger, migrateDisclosures } from './disclosure.js';
import type { Version } from './file-selection.js';

type Answer = ReturnType<typeof verifyFileAnswer>;
type Relation = { actor: string; taskId: string; proof: string };
type PrivateFile = Version & { fileName: string; version: 1; expiresAt: number };

export class AttachmentFailure extends Error {
  constructor(readonly status: 404 | 409) { super(); }
}

// 每个隔离租户使用独立的 Assistant 库。只保存原版绑定，字节始终由 File 持有。
export function openAttachments(database: string, now = Date.now) {
  const sql = postgres(database, { max: 5, onnotice() { }, connect_timeout: 5 });
  async function migrate() {
    await sql.begin(async tx => {
      await tx`SELECT pg_advisory_xact_lock(141401)`;
      await tx`CREATE SCHEMA IF NOT EXISTS assistant`;
      await migrateDisclosures(tx);
      await tx`CREATE TABLE IF NOT EXISTS assistant.private_files (
        file uuid PRIMARY KEY, version uuid NOT NULL, actor uuid NOT NULL, upload uuid NOT NULL,
        filename text, deadline bigint NOT NULL, digest text, UNIQUE(actor,upload))`;
      await tx`CREATE TABLE IF NOT EXISTS assistant.private_chats (
        chat uuid PRIMARY KEY, file uuid NOT NULL REFERENCES assistant.private_files,
        origin uuid NOT NULL, request uuid NOT NULL, UNIQUE(file,origin,request))`;
      await tx`CREATE TABLE IF NOT EXISTS assistant.private_runs (
        run uuid PRIMARY KEY, chat uuid NOT NULL REFERENCES assistant.private_chats ON DELETE CASCADE,
        seq bigserial, request uuid NOT NULL, question text NOT NULL, proof text,
        status text NOT NULL DEFAULT 'waiting', lease uuid, until_ms bigint, verification jsonb,
        attempt integer NOT NULL DEFAULT 0, sent boolean NOT NULL DEFAULT false,
        result jsonb, cancellation uuid, UNIQUE(chat,request))`;
      await tx`REVOKE ALL ON assistant.private_runs,assistant.private_chats,assistant.private_files FROM PUBLIC`;
    });
  }

  function fresh(file?: PrivateFile): asserts file is PrivateFile {
    if (!file?.fileName || !Number.isSafeInteger(file.expiresAt) || file.expiresAt <= now())
      throw new AttachmentFailure(404);
  }
  const fields = sql`f.file AS "fileId",f.version AS "versionId",1 AS version,
    f.filename AS "fileName",f.deadline::float8 AS "expiresAt"`;

  async function verifyBytes(actor: string, file: Version, bytes: Buffer) {
    const digest = createHash('sha256').update(bytes).digest('hex');
    const [match] = await sql`SELECT 1 FROM assistant.private_files
      WHERE actor=${actor} AND file=${file.fileId} AND version=${file.versionId}
        AND deadline>${now()} AND digest=${digest}`;
    if (!match) throw Error('原版内容不可确认');
  }

  async function bind(actor: string, request: string, file: PrivateFile, bytes: Buffer) {
    const digest = createHash('sha256').update(bytes).digest('hex');
    fresh(file);
    return sql.begin(async tx => {
      await tx`INSERT INTO assistant.private_files VALUES
        (${file.fileId},${file.versionId},${actor},${request},${file.fileName},${file.expiresAt},${digest})
        ON CONFLICT DO NOTHING`;
      const [rowFile] = await tx<(PrivateFile & { digest: string })[]>`SELECT ${fields},digest FROM assistant.private_files f
        WHERE actor=${actor} AND upload=${request} FOR UPDATE`;
      if (!rowFile) throw new AttachmentFailure(404);
      const { digest: existing, ...stored } = rowFile;
      fresh(stored);
      if (existing !== digest) throw new AttachmentFailure(409);
      if (!isDeepStrictEqual(stored, file)) throw new AttachmentFailure(409);
      const [row] = await tx<{ chat: string }[]>`INSERT INTO assistant.private_chats VALUES
        (${randomUUID()},${file.fileId},${file.fileId},${request})
        ON CONFLICT(file,origin,request) DO UPDATE SET request=excluded.request RETURNING chat`;
      return row!.chat;
    });
  }

  async function selection(actor: string, chat: string) {
    const [file] = await sql<PrivateFile[]>`SELECT ${fields} FROM assistant.private_files f
      JOIN assistant.private_chats USING(file) WHERE chat=${chat} AND actor=${actor}`;
    fresh(file);
    return file;
  }

  async function reuse(actor: string, chat: string, request: string) {
    const [row] = await sql<{ chat: string }[]>`INSERT INTO assistant.private_chats
      SELECT ${randomUUID()},file,chat,${request} FROM assistant.private_files
      JOIN assistant.private_chats USING(file) WHERE chat=${chat} AND actor=${actor}
        AND deadline>${now()} AND filename IS NOT NULL FOR SHARE
      ON CONFLICT(file,origin,request) DO UPDATE SET request=excluded.request RETURNING chat`;
    if (!row) throw new AttachmentFailure(404);
    return row.chat;
  }

  // 到期只留防重标识。披露计量独立留存，必须有 File 永久删除确认才可清除。
  async function purge() {
    return sql.begin(async tx => {
      const expired = await tx`UPDATE assistant.private_files SET filename=NULL,digest=NULL
        WHERE deadline<=${now()} AND filename IS NOT NULL RETURNING file`;
      for (const row of expired) await tx`DELETE FROM assistant.private_chats WHERE file=${row.file}`;
      return expired.count;
    });
  }

  const runs = sql`assistant.private_runs r JOIN assistant.private_chats USING(chat)
    JOIN assistant.private_files f USING(file)`;
  async function runFile(actor: string, run: string) {
    const [file] = await sql<PrivateFile[]>`SELECT ${fields} FROM ${runs}
      WHERE run=${run} AND actor=${actor}`;
    fresh(file);
    return file;
  }
  async function ask(actor: string, chat: string, request: string, text: string,
    submit: (id: string) => Promise<Relation | null>) {
    const file = await selection(actor, chat);
    const id = randomUUID();
    const task = await submit(id);
    if (!task || task.actor !== actor || task.taskId !== id || !task.proof) throw new AttachmentFailure(404);
    fresh(file);
    const [row] = await sql<{ run: string; question: string }[]>`INSERT INTO assistant.private_runs
      (run,chat,request,question,proof) SELECT ${id},chat,${request},${text},${task.proof}
      FROM assistant.private_files JOIN assistant.private_chats USING(file)
      WHERE actor=${actor} AND chat=${chat} AND deadline>${now()} FOR SHARE
      ON CONFLICT(chat,request) DO UPDATE SET request=excluded.request RETURNING run,question`;
    if (!row) throw new AttachmentFailure(404);
    if (row.question !== text) throw new AttachmentFailure(409);
    return row.run;
  }

  async function history(actor: string, chat: string) {
    return sql<{ runId: string; text: string }[]>`SELECT run AS "runId",question AS text FROM ${runs}
      WHERE actor=${actor} AND chat=${chat} AND deadline>${now()} ORDER BY seq`;
  }
  async function cancel(actor: string, run: string, request: string) {
    const [row] = await sql<{ status: string }[]>`UPDATE assistant.private_runs r SET
      cancellation=coalesce(cancellation,${request}),proof=NULL,verification=NULL,lease=NULL,
      status=CASE WHEN status='waiting' THEN 'cancelled' ELSE status END
      FROM assistant.private_chats c JOIN assistant.private_files USING(file)
      WHERE c.chat=r.chat AND actor=${actor} AND run=${run} AND deadline>${now()} RETURNING status`;
    if (!row) throw new AttachmentFailure(404);
    return row.status;
  }

  async function pending() {
    return sql<{ taskId: string }[]>`SELECT run AS "taskId" FROM ${runs} WHERE status='waiting'
      AND deadline>${now()} AND (lease IS NULL OR until_ms<=${now()}) ORDER BY seq LIMIT 100`;
  }

  async function verify(id: string, body: unknown) {
    const found = await sql`SELECT 1 FROM ${runs} WHERE run=${id} AND status='waiting'
      AND lease IS NOT NULL AND until_ms>${now()} AND deadline>${now()}
      AND verification=${sql.json(JSON.parse(JSON.stringify(body)))}`;
    return found.count === 1;
  }

  async function claim(id: string) {
    const lease = randomUUID();
    const [row] = await sql<(PrivateFile & { actor: string; proof: string; question: string; sent: boolean; attempt: number })[]>`
      UPDATE assistant.private_runs r SET lease=${lease},until_ms=${now() + 60000},verification=NULL,attempt=attempt+1
      FROM assistant.private_chats c JOIN assistant.private_files f USING(file)
      WHERE c.chat=r.chat AND run=${id} AND deadline>${now()} AND status='waiting'
        AND (lease IS NULL OR until_ms<=${now()}) RETURNING ${fields},actor,proof,question,sent,attempt`;
    if (!row) return;
    const { actor, proof, question, sent, attempt, ...file } = row;
    const version = { fileId: file.fileId, versionId: file.versionId };
    const task = { actor, proof, taskId: id };
    function active() {
      fresh(file);
      return sql`run=${id} AND lease=${lease} AND until_ms>${now()} AND status='waiting'`;
    }
    async function ensure(change: Promise<{ count: number }>) {
      if ((await change).count !== 1) throw new AttachmentFailure(404);
      fresh(file);
    }
    async function register(target: 'Check' | 'Content', clientId: string, revision: string, callId: string) {
      const api = 'FileAttachment.' + target;
      const body = {
        actorId: actor, clientId, target: { application: 'File', api, operation: api, revision },
        call: { ...version, taskId: id, callId, purpose: 'qa' }
      };
      await ensure(sql`UPDATE assistant.private_runs SET verification=${sql.json(body)} WHERE ${active()}`);
    }
    async function clear() {
      await ensure(sql`UPDATE assistant.private_runs SET verification=NULL WHERE ${active()}`);
    }
    async function reserveModel() {
      await ensure(sql`UPDATE assistant.private_runs SET sent=true WHERE ${active()} AND NOT sent`);
    }
    async function finish(result?: Answer) {
      await ensure(sql`UPDATE assistant.private_runs SET proof=NULL,lease=NULL,verification=NULL,
        status=${result ? 'completed' : 'failed'},result=${result ? sql.json(JSON.parse(JSON.stringify(result))) : null}
        WHERE ${active()}`);
    }
    async function retry() {
      await ensure(sql`UPDATE assistant.private_runs SET verification=NULL,lease=NULL WHERE ${active()} AND NOT sent`);
    }
    return { task, file, version, question, sent, attempt, register, clear, reserveModel, finish, retry };
  }

  const reserve = disclosureLedger(sql, 'private-attachments');
  async function snapshot(actor: string, run: string) {
    const [row] = await sql<{ status: string; result: Answer | null; file: string; version: string }[]>`
      SELECT status,result,file,version FROM ${runs}
      WHERE actor=${actor} AND run=${run} AND deadline>${now()}`;
    if (!row) throw new AttachmentFailure(404);
    const { status, result, file, version } = row;
    const entries = result?.sources.map(([evidenceId, entry]) => {
      const { source } = entry;
      if (status !== 'completed' || entry.runId !== run || !('fileId' in source) ||
        source.fileId !== file || source.versionId !== version || source.parser !== 'text-lines-v1' ||
        !result.segments.some(s => s.kind === 'fact' && s.evidenceIds.includes(evidenceId)) ||
        createHash('sha256').update(source.excerpt).digest('hex') !== entry.fingerprint)
        throw new AttachmentFailure(404);
      return { evidenceId, source };
    }) ?? [];
    return { status, result, entries };
  }

  async function citation(actor: string, run: string, evidenceId: string) {
    const item = (await snapshot(actor, run)).entries.find(e => e.evidenceId === evidenceId);
    if (!item) throw new AttachmentFailure(404);
    return { first: item.source.line, last: item.source.line, excerpt: item.source.excerpt };
  }

  async function result(actor: string, run: string, meter = false) {
    const { status, result, entries } = await snapshot(actor, run);
    if (!result) return { body: { status } };
    const parts = entries.flatMap(({ source: s }) => s.position ?
      [{ fileId: s.fileId, versionId: s.versionId, ...s.position, text: s.excerpt }] : []);
    const delivery = meter && parts.length && parts.length === entries.length ? await reserve(actor, [parts]) : undefined;
    const evidence = entries.map(({ evidenceId, source: s }) => ({
      evidenceId, first: s.line, last: s.line, ...delivery?.allowed[0] && { excerpt: s.excerpt },
    }));
    return { body: { status, answer: result.segments.map(s => s.text).join(''), evidence }, finish: delivery?.finish };
  }

  return {
    migrate, fresh: (file: PrivateFile) => fresh(file), bind, selection, reuse, purge, runFile, ask, history, cancel,
    pending, verify, verifyBytes, claim, result, citation, close: () => sql.end()
  };
}
