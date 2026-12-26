import { randomUUID } from 'node:crypto';
import postgres from 'postgres';

type Version = { fileId: string; versionId: string };
type Launch = { requestId: string; assistantId: string; items: Version[] };
type Metadata = (item: Version) => Promise<Version & { fileName: string; version: number; type: string } | null>;
type Row = { items: Version[]; conversation: string | null; temporary: boolean | null; expires: Date };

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
      await tx`REVOKE ALL ON assistant.file_launches FROM PUBLIC`;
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
  async function load(actor: string, id: string, byLaunch: boolean, metadata: Metadata) {
    if (!fileUuid(actor) || !fileUuid(id)) return null;
    const [row] = await sql<Row[]>`
      SELECT items, conversation, temporary, expires FROM assistant.file_launches
      WHERE ${sql(byLaunch ? 'launch' : 'conversation')}=${id} AND tenant=${tenant} AND actor=${actor} AND NOT deleted
        AND source='File' AND target='Assistant' AND assistant=${assistantId}`;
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
  async function read(actor: string, conversationId: string, metadata: Metadata) {
    const row = await load(actor, conversationId, false, metadata);
    return row ? { conversationId, assistantId, temporary: row.temporary, mode: 'selectedOnly', launchFiles: row.files, turns: [] } : null;
  }
  return { issue, redeem, read, migrate, close: () => sql.end() };
}
