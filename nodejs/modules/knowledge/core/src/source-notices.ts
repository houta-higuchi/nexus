import { connect, type GetMessage } from 'amqplib';
import postgres from 'postgres';
import { uuid } from './index-machine.js';
import { computeMembership, type KnowledgeBase, type Membership } from './membership.js';
import { sourceAuthority, type SourceAccess } from './source-authority.js';
import { changes } from './source-sync.js';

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
  async function migrate() {
    await sql.begin(async tx => {
      await tx`SELECT pg_advisory_xact_lock(202024)`;
      await tx`CREATE SCHEMA IF NOT EXISTS knowledge`;
      await tx`CREATE TABLE IF NOT EXISTS knowledge.source_scopes (
        binding jsonb PRIMARY KEY, generation bigint NOT NULL DEFAULT 0,
        revision bigint NOT NULL DEFAULT -1, authorization_version text, members jsonb
      )`;
      await tx`CREATE TABLE IF NOT EXISTS knowledge.source_receipts (
        binding jsonb NOT NULL, event uuid NOT NULL, revision bigint NOT NULL,
        PRIMARY KEY(binding,event)
      )`;
    });
  }

  async function apply(event: { id: string; revision: number }, signal: AbortSignal) {
    const session = await access(event.id, signal);
    const expected = await session.current();
    if (event.revision > expected.revision) throw Error('来源修订落后于通知');
    await sql`INSERT INTO knowledge.source_scopes(binding) VALUES (${key}) ON CONFLICT DO NOTHING`;
    const [state] = await sql`SELECT generation,revision,authorization_version,members FROM knowledge.source_scopes
      WHERE binding=${key}`;
    if (!state || Number(state.revision) > expected.revision) throw Error('来源修订回退');
    const [receipt] = await sql`SELECT revision FROM knowledge.source_receipts WHERE binding=${key} AND event=${event.id}`;
    if (receipt && Number(receipt.revision) !== event.revision) throw Error('来源事件冲突');
    const same = Number(state.revision) === expected.revision && state.authorization_version === expected.authorizationVersion;
    const files = same ? [] : await session.read(expected);
    const members: Projection = same ? state.members : config.bases.map(base =>
      ({ baseId: base.id, members: computeMembership(base, files) }));
    signal.throwIfAborted();
    await sql.begin(async tx => {
      if (!same) {
        const result = await tx`UPDATE knowledge.source_scopes SET generation=generation+1,
          revision=${expected.revision}, authorization_version=${expected.authorizationVersion}, members=${JSON.stringify(members)}::text::jsonb
          WHERE binding=${key} AND generation=${state.generation}`;
        if (!result.count) throw Error('来源同步冲突');
      }
      const inserted = await tx`INSERT INTO knowledge.source_receipts AS r(binding,event,revision)
        VALUES(${key},${event.id},${event.revision}) ON CONFLICT(binding,event)
        DO UPDATE SET revision=excluded.revision WHERE r.revision=excluded.revision`;
      if (!inserted.count) throw Error('来源事件冲突');
    });
    // Restricted worker result. Never expose this projection to user retrieval.
    return { status: same ? 'unchanged' : 'applied', ...expected, members };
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
  return { migrate, consume, close: () => sql.end() };
}
