import { randomUUID } from 'node:crypto';
import { isDeepStrictEqual } from 'node:util';
import { Worker } from 'node:worker_threads';
import { temperatureStatistics, type measureTemperature, type ManifestFile, type ManifestHeader, type ManifestSource } from './manifest.js';

type Scope = { scopeId: string; sourceRevision: string; directoryIds: string[] };
type Operation = 'Statistics.Temperature' | 'Statistics.Resolve' | 'Statistics.Compute' | 'Statistics.Deliver';
type Authority = {
  authorize(operation: Operation): Promise<string>;
  freeze(scope: Scope, requestId: string): Promise<ManifestHeader>;
  page: ManifestSource['page'];
  input(id: string, file: ManifestFile): Promise<Uint8Array | null>;
  check(id: string): Promise<void>;
};
export type ResolveStatistics = (actor: string, baseId: string, signal: AbortSignal) => Promise<Scope | null>;
class InvalidCsv extends Error {}
export class StatisticsHidden extends Error {}
export class StatisticsExpired extends Error {}

// Parsing and scanning stay in the request. A worker has no service credentials
// and can return only the two counters or a per-file disposition.
let activeParsers = 0;
async function measureCsv(file: ManifestFile, bytes: Uint8Array, limit: number, signal: AbortSignal) {
  signal.throwIfAborted();
  if (activeParsers >= 2) throw Error('解析繁忙');
  const input = Uint8Array.from(bytes);
  const worker = new Worker(new URL('./temperature-worker.js', import.meta.url), {
    env: {}, execArgv: [], resourceLimits: { maxOldGenerationSizeMb: 384 },
    workerData: { file, bytes: input, limit }, transferList: [input.buffer],
  });
  activeParsers++;
  let abort: (() => void) | undefined;
  try {
    return await new Promise<ReturnType<typeof measureTemperature>>((resolve, reject) => {
      abort = () => reject(signal.reason);
      signal.addEventListener('abort', abort, { once: true });
      worker.once('message', resolve);
      worker.once('error', reject);
      worker.once('exit', () => reject(Error('解析中断')));
    });
  } finally {
    if (abort) signal.removeEventListener('abort', abort);
    await worker.terminate();
    activeParsers--;
  }
}

export async function controlledStatistics(baseId: string, resolve: ResolveStatistics, authority: Authority,
  policy: Parameters<typeof temperatureStatistics>[1], signal: AbortSignal) {
  const actor = await authority.authorize('Statistics.Temperature');
  let scope: Scope | undefined;
  let manifest: ManifestHeader | undefined;
  async function permit(operation: Operation) {
    signal.throwIfAborted();
    if (await authority.authorize(operation) !== actor) throw new StatisticsHidden();
  }
  async function renew() {
    if (scope) await permit('Statistics.Temperature');
    await permit('Statistics.Resolve');
    const current = await resolve(actor, baseId, signal);
    if (!current || scope && !isDeepStrictEqual(current, scope)) throw new StatisticsHidden();
    scope ??= structuredClone(current);
    await permit('Statistics.Compute');
    return true;
  }
  const result = await temperatureStatistics({
    now: Date.now,
    orderedByFileId: true,
    canRecover: error => error instanceof InvalidCsv,
    async open() {
      manifest = await authority.freeze(scope!, randomUUID());
      return manifest;
    },
    async allows(id) {
      if (id) await authority.check(id);
      return true;
    },
    page: authority.page,
    async measure(file) {
      const bytes = await authority.input(manifest!.id, file);
      if (!bytes) throw new InvalidCsv();
      try {
        return await measureCsv(file, bytes, policy.rule.limitCelsius, signal);
      } finally {
        bytes.fill(0);
      }
    },
  }, policy, signal, renew);
  if (!manifest || !result) throw new StatisticsHidden();
  await permit('Statistics.Deliver');
  await authority.check(manifest.id);
  signal.throwIfAborted();
  if (result.reason === 'expired' || Date.now() >= manifest.expiresAt) throw new StatisticsExpired();
  return result;
}
