import { json } from './iam.js';
import { bytes, decision, delegation, empty, requireScope, ScopeError, use, uuid,
  type ScopeTrace, type ScopeConfig, type ScopeService, type Send } from './scope.js';
import type { Version } from './validation.js';

const display = ['cutoff', 'device', 'rule', 'status', 'reason', 'fileId', 'versionId', 'inputs',
  'coverage', 'observations', 'observedExceeded', 'overallExceeded'];
const permissions = {
  'Statistics.Temperature': use('temperature', display),
  'Statistics.Resolve': use('resolve', ['baseId', 'scopeId', 'sourceRevision', 'directoryIds', 'rule']),
  'Statistics.Compute': use('compute', ['device', 'temperature', 'observations', 'observedExceeded',
    'overallExceeded', 'coverage'], 'Read', [], { device: 'filter', temperature: 'aggregate',
    observations: 'aggregate', observedExceeded: 'aggregate', overallExceeded: 'aggregate', coverage: 'aggregate' }),
  'Statistics.Deliver': use('deliver', display),
};
type Scope = { scopeId: string; sourceRevision: string; directoryIds: string[] };
function name(value: string) {
  return typeof value === 'string' && value.trim() === value && value.length && value.length <= 128 &&
    !/\p{Cc}/u.test(value);
}

export function statisticsSite(config: ScopeConfig, site: string, online: ScopeService, send: Send = fetch, trace?: ScopeTrace) {
  const authorize = decision('statistics', config, site, permissions, send, undefined, trace);
  const call = delegation('statistics', config, online, send, trace);
  return (token: string, signal: AbortSignal) => {
    const source = 'Statistics.Temperature';
    const common = { token, source, purpose: 'statistics', method: 'POST' } as const;
    return {
      authorize: (api: keyof typeof permissions) => authorize(token, api, signal),
      async freeze(scope: Scope, requestId: string) {
        const { scopeId, sourceRevision, directoryIds } = scope;
        requireScope(uuid(requestId) && name(scopeId) && name(sourceRevision) && Array.isArray(directoryIds) &&
          directoryIds.length === 2 && directoryIds.every(uuid) && directoryIds[0] !== directoryIds[1]);
        const args = { requestId, scopeId, sourceRevision, directoryIds, ruleId: 'synthetic-temperature-v1' };
        return call({ ...common, target: 'FileStatistics.Freeze', path: '', args, body: args }, async response => {
          const result = await json(response);
          const { id, cutoff, expiresAt, total } = result;
          requireScope(Object.keys(result).length === 4 && uuid(id) && Number.isSafeInteger(cutoff) &&
            Number.isSafeInteger(expiresAt) && expiresAt === cutoff + 900000 &&
            Number.isSafeInteger(total) && total >= 0 && total <= 10000);
          if (trace) trace.manifestId = id;
          return { id, cutoff: Number(cutoff), expiresAt: Number(expiresAt), total: Number(total) };
        }, signal);
      },
      async check(id: string) {
        requireScope(uuid(id));
        return call({ ...common, target: 'FileStatistics.Check', path: '/' + id + '/check', args: { id } }, empty, signal);
      },
      async page(id: string, offset: number) {
        requireScope(uuid(id) && Number.isSafeInteger(offset) && offset >= 0 && offset <= 10000);
        return call({ ...common, target: 'FileStatistics.Page', path: '/' + id + '/pages',
          args: { id, offset }, body: { offset } }, async response => {
          const page = await json(response, 256 * 1024);
          const { items, end } = page;
          requireScope(Object.keys(page).length === 4 && uuid(page.id) && Number.isSafeInteger(page.offset) &&
            typeof end === 'boolean' && Array.isArray(items) && items.length <= 1000 &&
            items.every(item => item && Object.keys(item).length === 3 && uuid(item.fileId) && uuid(item.versionId) &&
              (item.matches === 1 || item.matches === 2)));
          return { id: page.id, offset: Number(page.offset), end, items: items as (Version & { matches: number })[] };
        }, signal);
      },
      async input(id: string, { fileId, versionId }: Version) {
        requireScope(uuid(id) && uuid(fileId) && uuid(versionId));
        return call({ ...common, target: 'FileStatistics.Input', method: 'GET', args: { id, fileId, versionId },
          path: '/' + id + '/files/' + fileId + '/versions/' + versionId },
        response => bytes(response, 'text/csv', 16 * 1024 ** 2), signal).catch(error => {
          if (error instanceof ScopeError && error.status === 422) return null;
          throw error;
        });
      },
    };
  };
}
