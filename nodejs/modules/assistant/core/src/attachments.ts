import { setTimeout as delay } from 'node:timers/promises';
import postgres from 'postgres';
import { createHash, randomUUID } from 'node:crypto';
import { isDeepStrictEqual } from 'node:util';
import type { verifyFileAnswer } from './file-answer.js';
import { disclosureLedger, migrateDisclosures } from './disclosure.js';
import { fileUuid, type Version } from './file-selection.js';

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
    async function update(change: postgres.PendingQuery<postgres.Row[]>, beforeSend = false) {
      await sql.begin(async tx => {
        const [locked] = await tx<(PrivateFile & { until: number })[]>`
          SELECT ${fields},until_ms::float8 AS until FROM ${runs}
          WHERE run=${id} AND lease=${lease} AND status='waiting' AND (NOT ${beforeSend} OR NOT sent)
          FOR UPDATE OF r`;
        fresh(locked);
        if (locked.until <= now()) throw new AttachmentFailure(404);
        const changed = await tx`UPDATE assistant.private_runs SET ${change} WHERE run=${id}`;
        if (changed.count !== 1 || locked.until <= now()) throw new AttachmentFailure(404);
        fresh(locked);
      });
    }
    async function register(target: 'Check' | 'Content', clientId: string, revision: string, callId: string) {
      const api = 'FileAttachment.' + target;
      const body = {
        actorId: actor, clientId, target: { application: 'File', api, operation: api, revision },
        call: { ...version, taskId: id, callId, purpose: 'qa' }
      };
      await update(sql`verification=${sql.json(body)}`);
    }
    async function clear() {
      await update(sql`verification=NULL`);
    }
    async function reserveModel() {
      await update(sql`sent=true`, true);
    }
    async function finish(result?: Answer) {
      await update(sql`proof=NULL,lease=NULL,verification=NULL,
        status=${result ? 'completed' : 'failed'},result=${result ? sql.json(JSON.parse(JSON.stringify(result))) : null}`);
    }
    async function retry() {
      await update(sql`verification=NULL,lease=NULL`, true);
    }
    async function valid() {
      const found = await sql`SELECT 1 FROM ${runs} WHERE run=${id} AND lease=${lease} AND status='waiting'
        AND until_ms>${now()} AND deadline>${now()}`;
      return found.count === 1;
    }
    return { task, file, version, question, sent, attempt, valid, register, clear, reserveModel, finish, retry };
  }

  async function wake(message: { taskId: string }, ports: {
    clientId: string; revision: string;
    admit(task: Relation, signal: AbortSignal): Promise<{ actor: string; taskId: string } | null>;
    authorize(task: Relation, operation: string, signal: AbortSignal): Promise<unknown>;
    content(task: Relation & { callId: string }, file: Version, signal: AbortSignal): Promise<Buffer>;
    check(task: Relation & { callId: string }, file: Version, signal: AbortSignal): Promise<void>;
    transient(error: unknown): boolean;
    answer(input: {
      task: Relation; version: Version; file: PrivateFile; bytes: Buffer; question: string; signal: AbortSignal;
      required(action: string): Promise<void>; check(): Promise<{ callId: string }[]>; reserveModel(): Promise<void>;
    }): Promise<Answer>;
  }, abort?: AbortSignal) {
    if (!fileUuid(message?.taskId) || Object.keys(message).length !== 1) return false;
    const claimed = await claim(message.taskId);
    if (!claimed) return false;
    const lease = claimed;
    const { task, file, version } = lease;
    const timeout = AbortSignal.timeout(50000);
    const stopped = new AbortController();
    const signal = AbortSignal.any([timeout, stopped.signal, ...(abort ? [abort] : [])]);
    // Cancellation may arrive through another process while an outbound call is pending.
    async function monitor() {
      while (!signal.aborted) {
        await delay(250, undefined, { signal });
        if (!await lease.valid()) stopped.abort();
      }
    }
    const watching = monitor().catch(() => stopped.abort());
    let sent = lease.sent;

    async function required(use: string) {
      // 在本次选中的单个 TXT 内查找和补全相邻行，均只使用 Retrieve。
      const api = use === 'Tool' || use === 'Expand' ? 'Retrieve' : use;
      await ports.authorize(task, 'Attachment.' + api, signal);
      await lease.clear();
    }
    async function call(target: 'Check' | 'Content') {
      const callId = randomUUID();
      await lease.register(target, ports.clientId, ports.revision, callId);
      const job = { ...task, callId };
      try {
        if (target === 'Content') return await ports.content(job, version, signal);
        await ports.check(job, version, signal);
        return callId;
      } finally {
        await lease.clear();
      }
    }
    async function check() {
      const callId = await call('Check');
      if (typeof callId !== 'string') throw Error();
      return [{ callId }];
    }

    try {
      if (!await ports.admit(task, signal) || sent || lease.attempt > 3) {
        await lease.finish();
        return false;
      }
      await required('Parse');
      await check();
      const bytes = await call('Content');
      if (!Buffer.isBuffer(bytes)) throw Error();
      await verifyBytes(task.actor, version, bytes);
      await required('Parse');
      await check();
      const answer = await ports.answer({ task, version, file, bytes, question: lease.question, signal,
        required, check, async reserveModel() {
          await lease.reserveModel();
          sent = true;
          signal.throwIfAborted();
        },
      });
      signal.throwIfAborted();
      await lease.finish(answer);
      return true;
    } catch (error) {
      if (error instanceof AttachmentFailure) return false;
      const retry = !sent && lease.attempt < 3 && ports.transient(error);
      try {
        if (retry) await lease.retry();
        else await lease.finish();
      } catch (failure) {
        if (!(failure instanceof AttachmentFailure)) throw failure;
      }
      return false;
    } finally {
      stopped.abort();
      await watching;
    }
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

  async function actions(check: (use: string) => Promise<void>, denied: (error: unknown) => boolean) {
    const allowed = [];
    for (const use of ['Reuse', 'Ask', 'Result', 'Cancel', 'Replay', 'Preview', 'Download']) {
      try { await check(use); allowed.push(use); }
      catch (error) {
        if (!denied(error)) throw error;
      }
    }
    await check('History');
    return allowed;
  }

  async function deliver(actor: string, run: string, action: 'Replay' | 'Result', consumed: boolean,
    check: (use: string) => Promise<void>, permit: (use: string) => Promise<void>, meterDenied: (error: unknown) => boolean) {
    if (action === 'Replay') {
      await check('Result');
      if (consumed) return;
    }
    let meter = true;
    try { await permit('Meter'); }
    catch (error) {
      if (!meterDenied(error)) throw error;
      meter = false;
    }
    const delivery = await result(actor, run, meter);
    try {
      if (action === 'Replay') await check('Result');
      await check(action);
    } catch (error) {
      await delivery.finish?.('unsent');
      throw error;
    }
    return delivery;
  }

  return {
    actions, deliver, migrate, fresh: (file: PrivateFile) => fresh(file), bind, selection, reuse, purge, runFile, ask, history, cancel,
    wake, pending, verify, verifyBytes, claim, result, citation, close: () => sql.end()
  };
}
