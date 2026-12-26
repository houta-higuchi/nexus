import { randomUUID } from 'node:crypto';
import { connect, type GetMessage } from 'amqplib';
import postgres from 'postgres';
import { uuid } from './index-machine.js';
import { computeMembership, type KnowledgeBase, type Membership } from './membership.js';
import { sourceAuthority, type SourceAccess } from './source-authority.js';
import { changes, scheduleReconciliation } from './source-sync.js';

interface Subscription extends SourceAccess {
  queue: string;
  broker: string;
  bases: KnowledgeBase[];
}

const route = 'File.SourceChanged.v1';

function decode(message: GetMessage, { tenant, scopeId }: Subscription) {
  if (message.fields.exchange !== route + '.' + scopeId.replaceAll('-', '') ||
    message.fields.routingKey !== route || message.properties.contentType !== 'application/json' ||
    message.content.length > 2048) return;
  try {
    const text = new TextDecoder('utf-8', { fatal: true }).decode(message.content);
    const data = JSON.parse(text);
    if (typeof data !== 'object' || !data || Object.keys(data).length !== 5 ||
      data.scopeId !== scopeId || data.tenant !== tenant || !uuid(data.id) || !changes.includes(data.kind) ||
      !Number.isSafeInteger(data.revision) || data.revision < 1 ||
      // SourceChanged has five scalar fields. Reject duplicate names before any identity calls.
      text.match(/"(?:[^"\\]|\\.)*"\s*:/g)?.length !== 5) return;
    return { id: data.id as string, revision: data.revision as number };
  } catch {
    return;
  }
}

type Projection = { baseId: string; members: Membership[] }[];

export function openSourceConsumer(url: string, settings: Subscription, send: (r: Request) => Promise<Response> = fetch) {
  const config = structuredClone(settings);
  const { tenant, scopeId, queue, broker } = config;
  const uri = URL.parse(broker);
  if (!uri || !uri.username || !uri.password || !queue ||
    uri.protocol !== 'amqps:' && !(uri.protocol === 'amqp:' && ['127.0.0.1', '[::1]'].includes(uri.hostname))) {
    throw Error('来源队列无效');
  }
  const access = sourceAuthority(config, send);
  const sql = postgres(url, { max: 2, onnotice() {}, connect_timeout: 5 });
  const key = sql.json({ tenant, scopeId, origin: config.origin, client: config.index.clientId });
  const rules = JSON.stringify(config.bases);
  async function migrate() {
    await sql.begin(async tx => {
      await tx`SELECT pg_advisory_xact_lock(202024)`;
      await tx`CREATE SCHEMA IF NOT EXISTS knowledge`;
      await tx`CREATE TABLE IF NOT EXISTS knowledge.source_scopes (
        binding jsonb PRIMARY KEY, generation bigint NOT NULL DEFAULT 0,
        revision bigint NOT NULL DEFAULT -1, authorization_version text, members jsonb
      )`;
      await tx`ALTER TABLE knowledge.source_scopes
        ADD COLUMN IF NOT EXISTS paused boolean NOT NULL DEFAULT true,
        ADD COLUMN IF NOT EXISTS rules jsonb`;
      await tx`CREATE TABLE IF NOT EXISTS knowledge.source_receipts (
        binding jsonb NOT NULL, event uuid NOT NULL, revision bigint NOT NULL,
        PRIMARY KEY(binding,event)
      )`;
    });
  }

  async function apply(event: { id: string; revision: number } | undefined, signal: AbortSignal) {
    // Claim before any remote reads. An interrupted attempt leaves the previous image sealed.
    const state = await sql.begin(async tx => {
      await tx`INSERT INTO knowledge.source_scopes(binding) VALUES (${key}) ON CONFLICT DO NOTHING`;
      const [previous] = await tx`SELECT revision, authorization_version, paused,
        rules = ${rules}::text::jsonb AS matches FROM knowledge.source_scopes WHERE binding=${key} FOR UPDATE`;
      const [claimed] = await tx`UPDATE knowledge.source_scopes SET paused=true, generation=generation+1
        WHERE binding=${key} RETURNING generation`;
      if (!previous || !claimed) throw Error('来源状态不可确认');
      return { revision: Number(previous.revision), authorizationVersion: previous.authorization_version,
        paused: previous.paused || !previous.matches, generation: claimed.generation };
    });
    let session = await access(event?.id ?? randomUUID(), signal, event ? 'Knowledge.Consume' : 'Knowledge.Reconcile');
    let expected = await session.current();
    const gap: boolean = state.paused || expected.revision > state.revision + 1;
    if (event && gap) {
      session = await access(randomUUID(), signal, 'Knowledge.Reconcile');
      expected = await session.current();
    }
    if (event && event.revision > expected.revision) throw Error('来源修订落后于通知');
    if (state.revision > expected.revision) throw Error('来源修订回退');
    const same = !!event && !gap && state.revision === expected.revision &&
      state.authorizationVersion === expected.authorizationVersion;
    let next: Projection | undefined;
    if (!same) {
      const files = await session.read(expected);
      next = config.bases.map(base => ({ baseId: base.id, members: computeMembership(base, files) }));
    }
    signal.throwIfAborted();
    const members = await sql.begin(async tx => {
      const [published] = await tx`UPDATE knowledge.source_scopes SET paused=false,
        revision=${expected.revision}, authorization_version=${expected.authorizationVersion},
        rules=${rules}::text::jsonb, members=coalesce(${next ? JSON.stringify(next) : null}::text::jsonb, members)
        WHERE binding=${key} AND generation=${state.generation} RETURNING members`;
      if (!published) throw Error('来源同步冲突');
      if (event) {
        const inserted = await tx`INSERT INTO knowledge.source_receipts AS r(binding,event,revision)
          VALUES(${key},${event.id},${event.revision}) ON CONFLICT(binding,event)
          DO UPDATE SET revision=excluded.revision WHERE r.revision=excluded.revision`;
        if (!inserted.count) throw Error('来源事件冲突');
      }
      return published.members as Projection;
    });
    // Restricted worker result. Never expose this projection to user retrieval.
    return {
      status: same ? 'unchanged' : 'applied', reconciled: !event || gap,
      previousRevision: state.revision < 0 ? null : state.revision, ...expected, members,
    };
  }

  async function resolve(baseId: string, user: {
    allowsBase(id: string, signal: AbortSignal): Promise<boolean>;
    allowsVersion(fileId: string, versionId: string, signal: AbortSignal): Promise<boolean>;
  }, signal = AbortSignal.timeout(30_000)) {
    const deadline = AbortSignal.any([signal, AbortSignal.timeout(30_000)]);
    if (await user.allowsBase(baseId, deadline) !== true) return;
    const [state] = await sql`SELECT revision, authorization_version, generation, members FROM knowledge.source_scopes
      WHERE binding=${key} AND NOT paused AND rules=${rules}::text::jsonb`;
    if (!state) return;
    const selected = (state.members as Projection).find(base => base.baseId === baseId);
    if (!selected) return;
    const session = await access(randomUUID(), deadline, 'Knowledge.Reconcile');
    const { revision, authorization_version } = state;
    async function current() {
      const actual = await session.current();
      return Number(revision) === actual.revision && authorization_version === actual.authorizationVersion;
    }
    if (!await current()) return;
    const allowed = [];
    for (const { fileId, versionId } of selected.members) {
      deadline.throwIfAborted();
      if (await user.allowsVersion(fileId, versionId, deadline) === true) allowed.push({ fileId, versionId });
    }
    if (!await current()) return;
    const [active] = await sql`SELECT 1 FROM knowledge.source_scopes
      WHERE binding=${key} AND NOT paused AND generation=${state.generation}`;
    deadline.throwIfAborted();
    if (active) return allowed;
  }

  async function consume(signal = AbortSignal.timeout(30_000)) {
    const connection = await connect(broker, { timeout: 5000 });
    connection.on('error', () => { /* Pending channel operations reject and unacknowledged deliveries return. */ });
    try {
      const channel = await connection.createChannel();
      channel.on('error', () => {});
      const message = await channel.get(queue, { noAck: false });
      if (!message) return { status: 'idle' };
      const event = decode(message, config);
      if (!event) {
        channel.reject(message, false);
        await channel.close();
        return { status: 'rejected' };
      }
      const result = await apply(event, AbortSignal.any([signal, AbortSignal.timeout(30_000)]));
      channel.ack(message);
      // Wait for the broker on this channel before closing the connection on channel zero.
      await channel.close();
      return result;
    } finally {
      await connection.close();
    }
  }
  function start(signal = AbortSignal.timeout(30_000)) {
    return apply(undefined, AbortSignal.any([signal, AbortSignal.timeout(30_000)]));
  }

  function schedule(intervalMs: number, report: (result?: Awaited<ReturnType<typeof start>>) => void) {
    return scheduleReconciliation(intervalMs, start, report);
  }

  return { migrate, start, schedule, consume, resolve, close: () => sql.end() };
}
