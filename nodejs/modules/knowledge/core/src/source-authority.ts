import { isDeepStrictEqual } from 'node:util';
import { machineToken } from '@nexus/file-access';
import { bytes, uuid } from './index-machine.js';
import type { KnowledgeFile } from './membership.js';

type Machine = { clientId: string; secret: string };
export interface SourceAccess {
  issuer: string;
  authority: string;
  origin: string;
  scopeId: string;
  tenant: string;
  revision: string;
  admission: string;
  data: string;
  reconcileData: string;
  worker: Machine;
  index: Machine;
}
type Operation = 'Knowledge.Consume' | 'Knowledge.Reconcile';
type Revision = { revision: number; authorizationVersion: string };

function valid(ok: unknown): asserts ok {
  if (!ok) throw Error('来源状态不可确认');
}
function nonempty(v: unknown): v is string {
  return typeof v === 'string' && !!v.trim();
}
function ids(values: unknown): values is string[] {
  return Array.isArray(values) && values.every(uuid) && new Set(values).size === values.length;
}
function checkMember(file: KnowledgeFile) {
  valid(Object.keys(file).every(k => ['fileId', 'name', 'type', 'origin', 'directories', 'tags',
    'versions', 'current', 'formal'].includes(k)));
  valid(uuid(file.fileId) && file.origin === 'file' && nonempty(file.type) &&
    (!('name' in file) || nonempty(file.name)) && ids(file.tags) && ids(file.versions) &&
    file.versions.length && Array.isArray(file.directories) &&
    file.directories.every(path => ids(path) && path.length));
  for (const key of ['current', 'formal'] as const) {
    if (key in file) valid(uuid(file[key]) && file.versions.includes(file[key]));
  }
}

export function sourceAuthority(config: SourceAccess, send: (r: Request) => Promise<Response>) {
  const { issuer, authority, origin, revision, scopeId, index, worker } = config;
  const credentials = [config.admission, config.data, config.reconcileData, index.secret, worker.secret];
  if (![issuer, authority, origin].every(value => {
    const url = URL.parse(value);
    return url && url.protocol === 'https:' && url.href === url.origin + '/';
  }) || !uuid(scopeId) || !nonempty(config.tenant) || !nonempty(revision) ||
    !nonempty(index.clientId) || !nonempty(worker.clientId) || index.clientId === worker.clientId ||
    new Set(credentials).size !== credentials.length ||
    !credentials.every(v => nonempty(v) && v.length >= 32)) {
    throw Error('来源绑定无效');
  }
  const taskToken = machineToken({ origin: issuer, ...worker, targetApplication: 'Assistant' }, send);
  const indexToken = machineToken({ origin: issuer, ...index, targetApplication: 'File' }, send);

  async function call(url: URL, token: string, signal: AbortSignal, input?: object,
                      headers?: Record<string, string>) {
    signal.throwIfAborted();
    const response = await send(new Request(url, {
      method: input ? 'POST' : 'GET', body: input && JSON.stringify(input),
      headers: { Authorization: 'Bearer ' + token, ...input && { 'Content-Type': 'application/json' }, ...headers },
      signal: AbortSignal.any([signal, AbortSignal.timeout(5000)]), redirect: 'error', credentials: 'omit', cache: 'no-store',
    }));
    const data = await bytes(response, 'application/json', headers ? 65536 : 8 * 1024 * 1024);
    valid(data);
    return { json: JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(data)), headers: response.headers };
  }

  async function authorize(taskId: string, signal: AbortSignal, operation: Operation) {
    const application = 'Assistant';
    const common = { schemaVersion: '1.0', mode: 'machine', stage: 'task' };
    const task = 'Knowledge.Sync';
    const proof = { 'X-Nexus-Subject-Proof': await taskToken(signal) };
    const { json, headers } = await call(new URL('/authorization/v1/decisions', authority), config.admission, signal, {
      ...common, application, api: task, operation: task, revision, capabilities: [],
    }, { ...proof, 'X-Nexus-Task-Id': taskId });
    const subjectId = headers.get('X-Nexus-Task-Actor');
    valid(uuid(subjectId) && headers.get('X-Nexus-Task-Id') === taskId && nonempty(json.decisionId) &&
      nonempty(json.snapshot) && isDeepStrictEqual(json, {
        schemaVersion: '1.0', stage: 'task', api: task, operation: task, revision,
        decisionId: json.decisionId, snapshot: json.snapshot, plans: [],
      }));
    const entry = { application, api: operation, operation, revision };
    const { json: decision } = await call(new URL('/authorization/v1/file-qa-decisions', authority),
      operation === 'Knowledge.Consume' ? config.data : config.reconcileData, signal,
      { ...common, entry, taskId, capabilities: ['fileQaAssignment'] }, proof);
    const { decisionId, snapshot, subject } = decision;
    const { sourceId, roleId } = subject.assignments[0];
    const fields = Object.fromEntries(['scopeId', 'revision', 'members'].map(key =>
      [key, { read: 'plain', permissions: ['write'] }]));
    valid(nonempty(decisionId) && nonempty(snapshot) && nonempty(sourceId) && uuid(roleId) &&
      isDeepStrictEqual(decision, { ...common, entry, taskId, decisionId, snapshot,
        subject: { subjectId, kind: 'service', clientId: worker.clientId, assignments: [{
          source: 'machine', sourceId, roleId, organizationId: null, feature: operation, resource: 'SourceScope',
          action: 'Edit', purpose: operation, boundary: 'global', mandatory: { type: 'all' }, fields,
        }] },
      }));
  }

  function session(token: string, signal: AbortSignal) {
    const path = '/internal/file/index-scopes/' + scopeId + '/';
    async function current(): Promise<Revision> {
      const { json } = await call(new URL(path + 'revision', origin), token, signal);
      valid(Object.keys(json).length === 2 && Number.isSafeInteger(json.revision) && json.revision >= 0 &&
        nonempty(json.authorizationVersion));
      return json;
    }
    async function read(expected: Revision): Promise<KnowledgeFile[]> {
      let cursor: string | undefined;
      const seen = new Set<string>();
      const files: KnowledgeFile[] = [];
      for (let page = 1; ; page++) {
        const { json } = await call(new URL(path + 'members', origin), token, signal, { expected, cursor });
        valid(json.page === page && Object.keys(json).length === 5 && isDeepStrictEqual(json.actual, expected) &&
          Array.isArray(json.items) && json.items.length <= 100);
        for (const file of json.items) {
          checkMember(file);
          valid(file.fileId > (files.at(-1)?.fileId ?? ''));
          files.push(file);
        }
        if (json.complete === true && json.nextCursor === null) break;
        valid(json.complete === false && json.items.length && nonempty(json.nextCursor) && !seen.has(json.nextCursor));
        cursor = json.nextCursor;
        seen.add(json.nextCursor);
      }
      valid(isDeepStrictEqual(await current(), expected));
      return files;
    }
    return { current, read };
  }
  return async (taskId: string, signal: AbortSignal, operation: Operation) => {
    await authorize(taskId, signal, operation);
    return session(await indexToken(signal), signal);
  };
}
