import { randomUUID } from 'node:crypto';
import { isDeepStrictEqual } from 'node:util';
import postgres from 'postgres';

type Version = { fileId: string; versionId: string };
type Authority = {
  authorize(task: string, tenant: string, signal: AbortSignal): Promise<void>;
  check(version: Readonly<Version>, signal: AbortSignal): Promise<unknown>;
};

// Only the dedicated task host supplies the tenant and authority. No external list of candidate versions.
export async function cleanupDisclosures(database: string, tenant: string, authority: Authority,
  signal = AbortSignal.timeout(60_000)) {
  if (!database || !tenant.trim()) throw Error('缺少清理范围');
  const sql = postgres(database, { max: 1, connect_timeout: 5, connection: { statement_timeout: 5000 } });
  const task = randomUUID();
  let removed = 0;
  let after: Version | undefined;
  try {
    for (;;) {
      await authority.authorize(task, tenant, signal);
      const cursor = after ? sql`AND (file,version) > (${after.fileId},${after.versionId})` : sql``;
      const versions: Version[] = await sql<Version[]>`SELECT DISTINCT file AS "fileId", version AS "versionId"
        FROM assistant.file_disclosures WHERE tenant=${tenant} ${cursor} ORDER BY file,version LIMIT 100`;
      for (const version of versions) {
        signal.throwIfAborted();
        const result = await authority.check(Object.freeze(version), signal);
        after = version;
        if (isDeepStrictEqual(result, { ...version, retired: false })) continue;
        if (!isDeepStrictEqual(result, { ...version, retired: true })) throw Error('版本不可确认');
        await authority.authorize(task, tenant, signal);
        signal.throwIfAborted();
        const deleted = await sql`DELETE FROM assistant.file_disclosures
          WHERE tenant=${tenant} AND file=${version.fileId} AND version=${version.versionId}`;
        removed += deleted.count;
      }
      if (versions.length < 100) return removed;
    }
  } finally {
    await sql.end();
  }
}
