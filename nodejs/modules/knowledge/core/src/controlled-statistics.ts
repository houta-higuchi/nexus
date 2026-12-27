import { randomUUID } from 'node:crypto';
import { isDeepStrictEqual } from 'node:util';
import { temperatureStatistics, type ManifestFile, type ManifestHeader, type ManifestSource } from './manifest.js';
import { tableParser } from './table.js';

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
    async read(file) {
      const bytes = await authority.input(manifest!.id, file);
      if (!bytes) throw new InvalidCsv();
      try {
        return tableParser.parse({ ...file, title: file.fileId, type: 'text/csv;charset=utf-8', bytes }, signal);
      } catch {
        throw new InvalidCsv();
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
