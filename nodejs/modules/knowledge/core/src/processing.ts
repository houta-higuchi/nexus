import { randomUUID } from 'node:crypto';
import postgres from 'postgres';

export class UnsupportedFormat extends Error {}

interface Version { fileId: string; versionId: string }
interface Job extends Version { share: string }
export interface FileInput extends Version { type: string; title: string; bytes: Uint8Array }
export interface ParsedFile extends Version { parseId: string }
export interface FileParser<T extends ParsedFile> {
  revision: string;
  parse(input: FileInput, signal: AbortSignal): T | Promise<T>;
}

export function openFileProcessing<T extends ParsedFile>(url: string, parser: FileParser<T>) {
  const sql = postgres(url, { max: 3, onnotice() {}, connect_timeout: 5 });
  const key = ({ share, fileId, versionId }: Job) =>
    sql.json({ share, fileId, versionId, parser: parser.revision, stage: 'parse' });

  async function migrate() {
    await sql.begin(async tx => {
      await tx`SELECT pg_advisory_xact_lock(202001)`;
      await tx`CREATE SCHEMA IF NOT EXISTS knowledge`;
      await tx`CREATE TABLE IF NOT EXISTS knowledge.file_parses (
        resource jsonb PRIMARY KEY, lease uuid NOT NULL, expires timestamptz NOT NULL,
        document jsonb, failed boolean NOT NULL DEFAULT false
      )`;
      await tx`ALTER TABLE knowledge.file_parses ADD COLUMN IF NOT EXISTS unsupported boolean NOT NULL DEFAULT false`;
    });
  }

  async function get(job: Job) {
    const [row] = await sql<{ document: T }[]>`SELECT document FROM knowledge.file_parses
      WHERE resource=${key(job)} AND document IS NOT NULL`;
    return row?.document;
  }

  // 只由已登记需求的 Worker 调用。IO 和解析在事务外，过期租约不能覆盖后继结果。
  async function process(job: Job, read: () => Promise<FileInput | undefined>, signal: AbortSignal) {
    const lease = randomUUID();
    const claimed = await sql`INSERT INTO knowledge.file_parses AS p (resource, lease, expires)
      VALUES (${key(job)}, ${lease}, clock_timestamp()+interval '30 seconds')
      ON CONFLICT(resource) DO UPDATE SET lease=excluded.lease, expires=excluded.expires
      WHERE NOT p.failed AND p.document IS NULL AND p.expires<=clock_timestamp()`;
    if (!claimed.count) {
      const [row] = await sql<{ failed: boolean; unsupported: boolean; parse_id: string | null }[]>
        `SELECT failed, unsupported, document->>'parseId' AS parse_id FROM knowledge.file_parses WHERE resource=${key(job)}`;
      if (row?.failed) return { status: row.unsupported ? 'unsupported' as const : 'processing' as const };
      if (!row?.parse_id) return { status: 'pending' as const };
      return { status: 'ready' as const, versionId: job.versionId, text: row.parse_id };
    }

    async function release(status: 'unavailable' | 'pending' | 'version') {
      await sql`DELETE FROM knowledge.file_parses WHERE resource=${key(job)} AND lease=${lease}`;
      return { status };
    }

    const matches = (file: Version) => file.fileId === job.fileId && file.versionId === job.versionId;
    let input: FileInput | undefined;
    try {
      signal.throwIfAborted();
      input = await read();
      signal.throwIfAborted();
    } catch {
      return release('unavailable');
    }
    if (!input) return release('pending');
    if (!matches(input)) return release('version');
    let doc: T | undefined;
    let unsupported = false;
    try {
      doc = await parser.parse(input, signal);
      if (!matches(doc) || !doc.parseId) return release('version');
    } catch (error) {
      unsupported = error instanceof UnsupportedFormat;
      // 确定的格式失败与暂时无法读取分离，同一解析策略复用失败状态。
      doc = undefined;
    }
    if (signal.aborted) return release('unavailable');
    const saved = await sql`UPDATE knowledge.file_parses SET failed=${!doc}, unsupported=${unsupported},
      document=${doc ? sql.json(JSON.parse(JSON.stringify(doc))) : null}
      WHERE resource=${key(job)} AND lease=${lease} AND expires>clock_timestamp()`;
    if (!saved.count) return { status: 'pending' as const };
    return doc ? { status: 'ready' as const, versionId: doc.versionId, text: doc.parseId } :
      { status: unsupported ? 'unsupported' as const : 'processing' as const };
  }

  // 受信宿主先关闭来源访问，再清理同一隔离范围、版本和解析策略。删除租约也阻止在途结果写回。
  async function forget(job: Job) {
    await sql`DELETE FROM knowledge.file_parses WHERE resource=${key(job)}`;
  }

  return { migrate, process, get, forget, revision: parser.revision, close: () => sql.end() };
}
