import type postgres from 'postgres';
import type { EvidenceBook, VerifiedClaim } from './evidence.js';
import { createHash, randomUUID } from 'node:crypto';
import { planDisclosure, type ExcerptLimits } from './excerpt.js';

export type Fragment = {
  fileId: string; versionId: string; mapping: string; visible: number; start: number; text: string;
};

export async function migrateDisclosures(tx: postgres.TransactionSql) {
  await tx`CREATE TABLE IF NOT EXISTS assistant.file_disclosures (
    tenant text NOT NULL, actor uuid NOT NULL, file uuid NOT NULL, version uuid NOT NULL,
    mapping text NOT NULL, visible integer NOT NULL,
    positions integer[] NOT NULL DEFAULT '{}', pending integer[] NOT NULL DEFAULT '{}', reservation uuid,
    PRIMARY KEY (tenant,actor,file,version),
    CHECK ((reservation IS NULL) = (cardinality(pending) = 0)))`;
  await tx`CREATE INDEX IF NOT EXISTS disclosure_versions ON assistant.file_disclosures(tenant,file,version)`;
  await tx`REVOKE ALL ON assistant.file_disclosures FROM PUBLIC`;
}

type History = { visible: number; mapping: string; positions: number[]; reservation: string | null };
export function disclosureLedger(sql: postgres.Sql, tenant: string) {
  // Each group contains the excerpts of one version in one answer. A history response may cover several.
  return async function reserve(actor: string, groups: Fragment[][], limits?: ExcerptLimits) {
    const allowed = groups.map(() => false);
    const versions = new Map<string, number[]>();
    for (const [index, group] of groups.entries()) {
      const first = group[0];
      if (!first || !first.mapping || group.some(part => part.fileId !== first.fileId ||
          part.versionId !== first.versionId || part.visible !== first.visible || part.mapping !== first.mapping)) continue;
      const key = first.fileId + '/' + first.versionId;
      if (!versions.has(key)) versions.set(key, []);
      versions.get(key)!.push(index);
    }
    const ticket = randomUUID();
    await sql.begin(async tx => {
      for (const key of [...versions.keys()].sort()) {
        const indices = versions.get(key)!;
        const { fileId, versionId, visible, mapping } = groups[indices[0]!]![0]!;
        await tx`INSERT INTO assistant.file_disclosures (tenant,actor,file,version,visible,mapping)
          VALUES (${tenant},${actor},${fileId},${versionId},${visible},${mapping}) ON CONFLICT DO NOTHING`;
        const where = tx`tenant=${tenant} AND actor=${actor} AND file=${fileId} AND version=${versionId}`;
        const [row] = await tx<History[]>`SELECT mapping,visible,positions,reservation
          FROM assistant.file_disclosures WHERE ${where} FOR UPDATE`;
        if (!row || row.mapping !== mapping || row.visible !== visible || row.reservation) continue;
        const pending: number[] = [];
        for (const i of indices) {
          const group = groups[i]!;
          if (group[0]!.mapping !== mapping || group[0]!.visible !== visible) continue;
          const parts = group.map(part => ({ ...part, kind: 'sentence' as const }));
          const fresh = planDisclosure(parts, visible, [...row.positions, ...pending], limits);
          if (fresh) {
            allowed[i] = true;
            pending.push(...fresh);
          }
        }
        if (pending.length) await tx`UPDATE assistant.file_disclosures
          SET pending=${tx.array(pending, 23)}, reservation=${ticket} WHERE ${where}`;
      }
    });
    return {
      allowed,
      async finish(outcome: 'sent' | 'unsent') {
        if (outcome !== 'sent' && outcome !== 'unsent') return;
        await sql`UPDATE assistant.file_disclosures
          SET positions=CASE WHEN ${outcome === 'sent'} THEN positions || pending ELSE positions END,
          pending='{}', reservation=NULL WHERE tenant=${tenant} AND actor=${actor} AND reservation=${ticket}`;
      },
    };
  };
}

type Selection = { runId: string; evidenceIds: string[] };
type Stored = {
  run: string; sources: ReturnType<EvidenceBook['save']>; items: { fileId: string; versionId: string }[];
};

export function fileExcerpts(sql: postgres.Sql, tenant: string, assistantId: string) {
  const reserve = disclosureLedger(sql, tenant);
  return async function excerpts(actor: string, deliveries: Selection[], limits?: ExcerptLimits) {
    const rows = await sql<Stored[]>`SELECT run,sources,items FROM assistant.file_runs JOIN assistant.file_launches USING(conversation)
      WHERE run=ANY(${sql.array(deliveries.map(x => x.runId))}::uuid[]) AND snapshot IS NOT NULL AND tenant=${tenant}
        AND actor=${actor} AND assistant=${assistantId} AND NOT deleted AND source='File' AND target='Assistant'
      ORDER BY ordinal`;
    const requested = new Map(deliveries.map(({ runId, evidenceIds }) => [runId, new Set(evidenceIds)]));
    const groups = [];
    for (const { run, sources, items } of rows) {
      for (const { fileId, versionId } of items) {
        const candidates = sources.flatMap(([id, entry]) => {
          const source = entry.source;
          if (entry.runId !== run || !('fileId' in source) || !source.position ||
              source.fileId !== fileId || source.versionId !== versionId ||
              createHash('sha256').update(source.excerpt).digest('hex') !== entry.fingerprint) return [];
          return [{ id, fileId, versionId, ...source.position, kind: 'sentence' as const, text: source.excerpt }];
        });
        // Check the whole answer even if a replay cursor or a single citation selects only a subset.
        const first = candidates[0];
        if (!first || candidates.some(x => x.mapping !== first.mapping || x.visible !== first.visible) ||
            !planDisclosure(candidates, first.visible, [], limits)) continue;
        const selected = candidates.filter(x => requested.get(run)?.has(x.id));
        if (selected.length) groups.push(selected);
      }
    }
    const { allowed, finish } = await reserve(actor, groups, limits);
    const quotes = new Map<string, string>();
    for (const [index, group] of groups.entries()) {
      if (allowed[index]) for (const { id, text } of group) quotes.set(id, text);
    }
    // Only annotate transient, verified response segments. The persisted snapshot stays fact-only.
    function annotate(segments: VerifiedClaim[]) {
      for (const segment of segments) {
        if (segment.kind !== 'fact') continue;
        for (const id of segment.evidenceIds) {
          const excerpt = quotes.get(id);
          if (excerpt) segment.text += '原文「' + excerpt + '」';
        }
      }
    }
    return { quotes, annotate, finish };
  };
}
