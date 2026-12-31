import type { ModelSession } from '@nexus/model-contracts';
import type { parseText } from './text.js';

export type Version = { fileId: string; versionId: string };
type Document = ReturnType<typeof parseText>;
type Source = Omit<Document, 'lines'> & { line: number; blockId: string; excerpt: string };
interface Query {
  text: string;
  previous?: string;
  versions(): Version[] | undefined;
  embedding: ModelSession<unknown>;
  signal?: AbortSignal;
}

export interface Database {
  query(sql: string, params?: string[]): Promise<{ rows: Record<string, unknown>[] }>;
}

export async function rerankCandidates<T extends { excerpt: string }>(
  model: ModelSession<unknown>, text: string, initial: T[], signal?: AbortSignal,
): Promise<T[]> {
  const order = await model.invoke({
    required: ['rerank'],
    parts: [
      { kind: 'user', level: 'Restricted', content: text },
      ...initial.map(source => ({
        kind: 'document' as const, level: 'Restricted' as const, content: source.excerpt,
      })),
    ],
  }, signal);
  if (!Array.isArray(order) || order.length !== initial.length ||
      new Set(order).size !== initial.length ||
      !order.every(i => Number.isInteger(i) && i >= 0 && i < initial.length)) {
    throw new Error('重排结果无效');
  }
  return order.map(i => initial[i]!);
}

export async function migrateRetrieval(db: Database) {
  await db.query('CREATE SCHEMA IF NOT EXISTS knowledge');
  await db.query(`CREATE TABLE IF NOT EXISTS knowledge.chunks (
    space text NOT NULL, file_id text NOT NULL, version_id text NOT NULL, line integer NOT NULL,
    section text NOT NULL, source jsonb NOT NULL, codes text[] NOT NULL, terms text[] NOT NULL,
    embedding vector NOT NULL, PRIMARY KEY (space, file_id, version_id, line)
  )`);
  await db.query('CREATE INDEX IF NOT EXISTS chunk_codes ON knowledge.chunks USING gin(codes)');
  await db.query('CREATE INDEX IF NOT EXISTS chunk_terms ON knowledge.chunks USING gin(terms)');
  await db.query(`CREATE TABLE IF NOT EXISTS knowledge.index_generations (
    tenant_id text NOT NULL, base_id text NOT NULL, generation text NOT NULL,
    index_space text NOT NULL, dimensions integer NOT NULL,
    attempt uuid NOT NULL, watermark text, validated boolean NOT NULL DEFAULT false,
    PRIMARY KEY (tenant_id, base_id, generation)
  )`);
  await db.query(`CREATE TABLE IF NOT EXISTS knowledge.index_heads (
    tenant_id text NOT NULL, base_id text NOT NULL, generation text NOT NULL,
    PRIMARY KEY (tenant_id, base_id),
    FOREIGN KEY (tenant_id, base_id, generation) REFERENCES knowledge.index_generations
  )`);
}

function identifiers(text: string) {
  const tokens = text.toUpperCase().match(/[A-Z0-9]+(?:-[A-Z0-9]+)*/g) ?? [];
  return [...new Set(tokens.filter(token => /[A-Z]/.test(token) && /\d/.test(token)))].sort();
}

function rewrite({ text, previous }: Query) {
  const extra: string[] = [];
  if (previous && /它|这台|该机|该故障/.test(text)) {
    const models = (s: string) => identifiers(s).filter(code => !/^E\d+$/.test(code));
    const alarms = (s: string) => identifiers(s).filter(code => /^E\d+$/.test(code));
    for (const group of [models, alarms]) {
      const prior = group(previous);
      if (!group(text).length && prior.length === 1) extra.push(prior[0]!);
    }
  }
  if (text.includes('水路不通')) extra.push('冷却管堵塞');
  return { original: text, rewritten: [text, ...extra].join(' ') };
}

function lexical(text: string) {
  const pairs = [...text.matchAll(/(?=(\p{Script=Han}{2}))/gu)].map(match => match[1]!);
  return [...new Set(pairs)];
}

function authorized(query: Query) {
  query.signal?.throwIfAborted();
  const versions = query.versions();
  if (!versions) throw new Error('检索权限不可确认');
  const keys = new Set(versions.map(file => JSON.stringify([file.fileId, file.versionId])));
  return {
    json: JSON.stringify(versions),
    allows: (source: Source) => keys.has(JSON.stringify([source.fileId, source.versionId])),
  };
}

function fuse(lists: Source[][]) {
  const scores = new Map<string, { source: Source; score: number }>();
  for (const hits of lists) {
    hits.forEach((source, index) => {
      const key = JSON.stringify([source.fileId, source.versionId, source.blockId]);
      const entry = scores.get(key) ?? { source, score: 0 };
      entry.score += 1 / (10 + index + 1);
      scores.set(key, entry);
    });
  }
  return [...scores.values()].sort((a, b) => b.score - a.score).map(item => item.source);
}

export function createRetrievalIndex(db: Database, options: {
  tenantId: string; baseId?: string; generation: string; indexSpace: string; dimensions: number;
}) {
  const { tenantId, generation, indexSpace, dimensions } = options;
  if (!tenantId || !generation || !indexSpace.trim() || !Number.isInteger(dimensions) ||
      dimensions < 1 || dimensions > 16000) throw new Error('索引配置无效');
  const owner = options.baseId ? [tenantId, options.baseId] : tenantId;
  const space = JSON.stringify([owner, generation, indexSpace, dimensions, 'cosine', 'text-lines-v1', 'section-v1']);

  async function vector(model: Query['embedding'], kind: 'user' | 'document', content: string, signal?: AbortSignal) {
    signal?.throwIfAborted();
    const result = await model.invoke({
      indexSpace, required: ['embedding'], parts: [{ kind, level: 'Restricted', content }],
    }, signal);
    signal?.throwIfAborted();
    if (!Array.isArray(result) || result.length !== dimensions ||
        !result.every(Number.isFinite) || !result.some(n => n !== 0)) throw new Error('向量无效');
    return JSON.stringify(result);
  }

  // 处理任务提供各行所属条目。整份版本一次写入，原文与增强输入分开。
  async function add(document: Document, sections: string[], embedding: Query['embedding'], signal?: AbortSignal) {
    const { lines, ...metadata } = document;
    if (metadata.parser !== 'text-lines-v1' || lines.length !== sections.length || lines.length > 1000) {
      throw new Error('索引输入无效');
    }
    const rows = [];
    for (const [i, excerpt] of lines.entries()) {
      if (!excerpt.trim()) continue;
      const section = sections[i];
      if (excerpt.length > 1024 || !section || section.length > 128) throw new Error('片段无效');
      const line = i + 1;
      const content = [document.title, section, excerpt].join('\n');
      rows.push({
        line, section, source: { ...metadata, line, blockId: 'line-' + line, excerpt },
        codes: identifiers(content), terms: lexical(content),
        embedding: await vector(embedding, 'document', content, signal),
      });
    }
    signal?.throwIfAborted();
    await db.query(`INSERT INTO knowledge.chunks
      SELECT $1, $2, $3, line, section, source, codes, terms, embedding::vector
      FROM jsonb_to_recordset($4::text::jsonb) AS t(
        line int, section text, source jsonb, codes text[], terms text[], embedding text)
      ON CONFLICT DO NOTHING`, [space, metadata.fileId, metadata.versionId, JSON.stringify(rows)]);
  }

  const scoped = `FROM knowledge.chunks c
    JOIN jsonb_to_recordset($2::text::jsonb) AS v("fileId" text, "versionId" text)
      ON file_id = v."fileId" AND version_id = v."versionId"
    WHERE space = $1`;

  async function rank(query: Query, rewritten: string, compare: boolean) {
    const codes = identifiers(rewritten);
    const terms = lexical(rewritten);
    const scope = authorized(query);
    const exactFilter = 'codes @> ARRAY(SELECT jsonb_array_elements_text($3::text::jsonb))';
    async function select(match: string[], condition: string, order: string, param?: string) {
      const args = [space, scope.json, JSON.stringify(match)];
      if (param !== undefined) args.push(param);
      const result = await db.query(`SELECT source ${scoped} AND ${exactFilter} AND ${condition}
        ORDER BY ${order}, file_id COLLATE "C", version_id COLLATE "C", line LIMIT 20`, args);
      return result.rows.map(row => row.source as Source);
    }
    const wanted = 'ARRAY(SELECT jsonb_array_elements_text($4::text::jsonb))';
    const encoded = vector(query.embedding, 'user', rewritten, query.signal);
    function channels(match: string[]) {
      return Promise.all([
        terms.length ? select(match, `terms && ${wanted}`,
          `(SELECT count(*) FROM unnest(terms) term WHERE term = ANY(${wanted}::text[])) DESC`, JSON.stringify(terms)) : [],
        encoded.then(value => select(match, 'embedding <=> $4::vector < 1', 'embedding <=> $4::vector', value)),
      ]);
    }
    const [exact, strict, baseline] = await Promise.all([
      codes.length ? select(codes, 'true', 'cardinality(codes)') : [],
      channels(codes),
      compare && codes.length ? channels([]) : undefined,
    ]);
    const { allows } = authorized(query);
    const [words, semantic] = baseline ?? strict;
    return {
      exact: exact.filter(allows), lexical: words.filter(allows), vector: semantic.filter(allows),
      rrf: fuse([exact, ...strict]).filter(allows),
    };
  }

  async function neighbors(top: Source, query: Query) {
    const result = await db.query(`SELECT source ${scoped}
      AND file_id = $3 AND version_id = $4 AND line IN ($5::int - 1, $5::int + 1)
      AND EXISTS (SELECT FROM knowledge.chunks h
        WHERE h.space = c.space AND h.file_id = c.file_id AND h.version_id = c.version_id
          AND h.line = $5::int AND h.section = c.section AND h.codes = c.codes)
      ORDER BY line`, [space, authorized(query).json, top.fileId, top.versionId, String(top.line)]);
    return result.rows.map(row => row.source as Source);
  }

  async function search(query: Query & { rerank?: ModelSession<unknown> }) {
    const input = rewrite(query);
    const { rrf } = await rank(query, input.rewritten, false);
    const initial = rrf.filter(authorized(query).allows).slice(0, 8);
    let ordered = initial;
    let degraded = false;
    if (query.rerank && initial.length) {
      try {
        ordered = await rerankCandidates(query.rerank, input.rewritten, initial, query.signal);
      } catch {
        query.signal?.throwIfAborted();
        degraded = true;
      }
    }
    const current = ordered.filter(authorized(query).allows);
    const top = current[0];
    const context = top ? await neighbors(top, query) : [];
    const { allows } = authorized(query);
    const hits = current.filter(hit => allows(hit) && !context.some(row =>
      row.fileId === hit.fileId && row.versionId === hit.versionId && row.line === hit.line));
    return { query: input, degraded, hits: hits.slice(0, 2), context: context.filter(allows) };
  }

  return { add, search, compare: (query: Query) => rank(query, rewrite(query).rewritten, true) };
}
