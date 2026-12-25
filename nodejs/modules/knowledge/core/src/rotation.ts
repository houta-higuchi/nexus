import { randomUUID } from 'node:crypto';
import { createRetrievalIndex, type Database, type Version } from './retrieval.js';

type Index = ReturnType<typeof createRetrievalIndex>;
type Query = Parameters<Index['search']>[0];
type Generation = { generation: string; indexSpace: string; dimensions: number };
type Snapshot = { revision: number; permissionRevision: number; versions: Version[] };

interface Source {
  tenantId: string;
  baseId: string;
  // 受信的索引授权范围，不代表用户的检索权限。
  snapshot(): Snapshot | undefined;
  read(file: Version, signal?: AbortSignal): Promise<{
    document: Parameters<Index['add']>[0]; sections: string[];
  } | undefined>;
  validate(compare: (text: string) => ReturnType<Index['compare']>): Promise<boolean>;
}

function key({ fileId, versionId }: Version) {
  return JSON.stringify([fileId, versionId]);
}

export class IndexPending extends Error {}

export function createIndexRotation(db: Database, source: Source) {
  const { tenantId, baseId } = source;
  if (!tenantId || !baseId) throw new Error('索引范围无效');
  const scope = [tenantId, baseId];

  function snapshot() {
    const state = source.snapshot();
    if (!state || ![state.revision, state.permissionRevision].every(n => Number.isSafeInteger(n) && n >= 0)) {
      throw new Error('索引权限或水位不可确认');
    }
    const { revision, permissionRevision } = state;
    const versions = state.versions.map(({ fileId, versionId }) => ({ fileId, versionId }));
    const keys = new Set(versions.map(key));
    if (keys.size !== versions.length || versions.some(v => !v.fileId || !v.versionId)) {
      throw new Error('索引版本无效');
    }
    return { versions, keys, watermark: JSON.stringify({ revision, permissionRevision, keys: [...keys].sort() }) };
  }

  async function refresh(config: Generation, embedding: Query['embedding'], signal?: AbortSignal) {
    signal?.throwIfAborted();
    const { generation, indexSpace, dimensions } = config;
    const index = createRetrievalIndex(db, { tenantId, baseId, generation, indexSpace, dimensions });
    // 同代配置不可变。后到的刷新使旧任务失去提交资格，不持锁调用外部模型。
    const attempt = randomUUID();
    const { rows: [prior] } = await db.query(`INSERT INTO knowledge.index_generations AS g
      (tenant_id, base_id, generation, index_space, dimensions, attempt) VALUES ($1, $2, $3, $4, $5, $6)
      ON CONFLICT (tenant_id, base_id, generation) DO UPDATE SET attempt = excluded.attempt, validated = false
      WHERE g.index_space = excluded.index_space AND g.dimensions = excluded.dimensions RETURNING watermark`,
      [...scope, generation, indexSpace, String(dimensions), attempt]);
    if (!prior) throw new Error('索引代次配置冲突');
    const built = new Set<string>(prior.watermark ? JSON.parse(String(prior.watermark)).keys : []);

    for (let pass = 0; pass < 4; pass++) {
      const { versions, watermark } = snapshot();
      const stale = new Error('索引水位已变化');
      const current = () => {
        signal?.throwIfAborted();
        if (snapshot().watermark !== watermark) throw stale;
        return versions;
      };
      try {
        for (const file of versions) {
          if (built.has(key(file))) continue;
          current();
          const item = await source.read({ ...file }, signal);
          current();
          if (!item || key(item.document) !== key(file)) throw new Error('索引版本不匹配');
          await index.add(item.document, item.sections, {
            invoke(input, signal) {
              current();
              return embedding.invoke(input, signal);
            },
          }, signal);
          built.add(key(file));
        }
        current();
        let evaluated = false;
        const passed = await source.validate(async text => {
          const results = await index.compare({ text, embedding, signal, versions: current });
          evaluated = true;
          return results;
        });
        current();
        if (!evaluated || passed !== true) throw new Error('索引验证失败');
        const result = await db.query(`UPDATE knowledge.index_generations SET watermark = $5, validated = true
          WHERE tenant_id = $1 AND base_id = $2 AND generation = $3 AND attempt = $4 RETURNING generation`,
          [...scope, generation, attempt, watermark]);
        if (!result.rows.length) throw new Error('索引刷新已被替代');
        return;
      } catch (error) {
        if (error !== stale) throw error;
      }
    }
    throw new IndexPending('索引尚未追平');
  }

  async function activate(generation: string) {
    const { watermark } = snapshot();
    const result = await db.query(`INSERT INTO knowledge.index_heads
      SELECT tenant_id, base_id, generation FROM knowledge.index_generations
      WHERE tenant_id = $1 AND base_id = $2 AND generation = $3 AND validated AND watermark = $4
      ON CONFLICT (tenant_id, base_id) DO UPDATE SET generation = excluded.generation RETURNING generation`,
      [...scope, generation, watermark]);
    if (!result.rows.length) throw new Error('索引未验证或已过期');
  }

  async function search(query: Query) {
    const { rows: [row] } = await db.query(`SELECT generation, index_space, dimensions, watermark
      FROM knowledge.index_heads JOIN knowledge.index_generations USING (tenant_id, base_id, generation)
      WHERE tenant_id = $1 AND base_id = $2`, scope);
    if (!row) throw new IndexPending('索引未就绪');
    const index = createRetrievalIndex(db, {
      tenantId, baseId, generation: String(row.generation),
      indexSpace: String(row.index_space), dimensions: Number(row.dimensions),
    });
    const verified = new Set<string>(JSON.parse(String(row.watermark)).keys);
    return index.search({
      ...query,
      versions() {
        const { keys } = snapshot();
        const eligible = query.versions()?.filter(file => keys.has(key(file)));
        if (eligible?.some(file => !verified.has(key(file)))) throw new IndexPending('索引尚未追平');
        return eligible;
      },
    });
  }

  return { refresh, activate, search };
}
