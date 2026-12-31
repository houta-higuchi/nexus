import { isDeepStrictEqual } from 'node:util';
import { endpoint, iamDenial, json, machineToken } from './iam.js';
import { id, proof } from './validation.js';

// Only validated identifiers cross the request-local audit boundary.
export type ScopeTrace = {
  actorId?: string; decisionId?: string; callId?: string; versionId?: string; manifestId?: string;
};
export type ScopeConfig = Readonly<{
  authority: string; issuer: string; file: string; sourceRevision: string; targetRevision: string;
}>;
export type ScopeService = Readonly<{ credential: string; clientId: string; secret: string }>;
export type Send = (request: Request) => Promise<Response>;
export class ScopeError extends Error {
  constructor(readonly status: 400 | 401 | 403 | 404 | 409 | 422 | 503) { super('Assistant scope'); }
}
export function requireScope(condition: unknown, status: ScopeError['status'] = 503): asserts condition {
  if (!condition) throw new ScopeError(status);
}
export function uuid(value: unknown): value is string {
  return id(value) && value === value.toLowerCase();
}
function single(value: unknown): value is string {
  return proof(value) && !value.includes(',');
}
export function bounded(signal?: AbortSignal) {
  const timeout = AbortSignal.timeout(30000);
  return signal ? AbortSignal.any([signal, timeout]) : timeout;
}
export async function protectedCall<T>(signal: AbortSignal, run: () => Promise<T>) {
  try {
    signal.throwIfAborted();
    const result = await run();
    signal.throwIfAborted();
    return result;
  } catch (error) {
    if (error instanceof ScopeError) throw error;
    throw new ScopeError(503);
  }
}

export function use(purpose: string, reads: string[], action = 'Read', writes: string[] = [],
  queries: Record<string, string> = {}) {
  const names = new Set([...reads, ...writes]);
  const fields = Object.fromEntries([...names].map(field => [field, {
    read: reads.includes(field) ? 'plain' : 'hidden',
    permissions: writes.includes(field) ? ['write'] : queries[field] ? [queries[field]] : [],
  }]));
  return { purpose, action, fields };
}
export type Uses = Record<string, ReturnType<typeof use>>;
type Group = 'private-attachments' | 'statistics';
const options = { redirect: 'error', credentials: 'omit', cache: 'no-store' } as const;
function operation(application: string, api: string, revision: string) {
  return { application, api, operation: api, revision };
}
async function authorized(response: Response) {
  const denial = await iamDenial(response);
  if (denial) throw new ScopeError(denial === 'Subject' ? 401 : 403);
  return json(response);
}

export function decision(group: Group, config: ScopeConfig, credential: string, uses: Uses, send: Send,
  verifier?: { clientId: string; roleId: string }, trace?: ScopeTrace) {
  const url = endpoint(config.authority, '/authorization/v1/' + group + '-decisions');
  const revision = config.sourceRevision;
  requireScope(single(credential) && credential.length >= 32 && single(revision));
  const attachment = group === 'private-attachments';
  const resource = attachment ? 'PrivateConversation' : 'TemperatureStatistics';
  const capabilities = [attachment ? 'privateAttachmentAssignment' : 'statisticsAssignment'];
  return (token: string, api: string, signal = AbortSignal.timeout(5000), taskId?: string) => protectedCall(signal, async () => {
    requireScope(Object.hasOwn(uses, api), 403);
    requireScope(single(token), 401);
    const entry = operation('Assistant', api, revision);
    const task = taskId !== undefined;
    if (task) requireScope(uuid(taskId) && attachment && !verifier, 403);
    const request = { schemaVersion: '1.0', stage: task ? 'task' : 'service',
      mode: verifier ? 'machine' : task ? 'onBehalfTask' : 'user', entry, ...(task && { taskId }) };
    const result = await authorized(await send(new Request(url, {
      ...options, method: 'POST', signal: AbortSignal.any([signal, AbortSignal.timeout(5000)]),
      headers: { authorization: 'Bearer ' + credential, 'X-Nexus-Subject-Proof': token,
        'content-type': 'application/json' },
      body: JSON.stringify({ ...request, capabilities }),
    })));
    const { decisionId, snapshot, subject } = result;
    const { subjectId, assignments } = subject;
    requireScope(single(decisionId) && single(snapshot) && uuid(subjectId) &&
      Array.isArray(assignments) && assignments.length &&
      isDeepStrictEqual(result, { ...request, decisionId, snapshot,
        subject: { subjectId, assignments, ...(verifier ?
          { kind: 'service', clientId: verifier.clientId } : { kind: 'user' }) } }));
    const sources = new Set<string>();
    for (const row of assignments) {
      const { sourceId, roleId } = row;
      requireScope(single(sourceId) && !sources.has(sourceId) && uuid(roleId) && isDeepStrictEqual(row, {
        roleId: verifier?.roleId ?? roleId, sourceId, source: verifier ? 'machine' : 'global',
        organizationId: null, feature: api, resource, boundary: verifier ? 'global' : 'self', mandatory: { type: 'all' }, ...uses[api],
      }));
      sources.add(sourceId);
    }
    if (trace) {
      requireScope(/^[a-f0-9]{32}$/.test(decisionId) && decisionId !== token && decisionId !== credential);
      trace.actorId ??= subjectId;
      trace.decisionId = decisionId;
    }
    return subjectId;
  });
}

type Invocation = {
  source: string; target: string; token: string; purpose: string; args: object;
  path: string; method: 'POST' | 'GET'; body?: object; task?: { taskId: string; callId: string };
};
const failures = { 401: 'Subject', 403: 'Operation', 404: 'NotFound', 409: 'Conflict', 422: 'InvalidInput' };

export function delegation(group: Group, config: ScopeConfig, service: ScopeService, send: Send, trace?: ScopeTrace) {
  const issue = endpoint(config.authority, '/authorization/v1/' + group + '-delegations');
  const file = endpoint(config.file, '/internal/file/' + (group === 'statistics' ? 'statistics-manifests' : group));
  const { credential, clientId, secret } = service;
  const { sourceRevision, targetRevision } = config;
  requireScope(single(credential) && credential.length >= 32 && single(sourceRevision) && single(targetRevision));
  const acquire = machineToken({ origin: config.issuer, clientId, secret, targetApplication: 'File' }, send);
  return <T>(request: Invocation, parse: (response: Response) => Promise<T>, signal?: AbortSignal) => {
    const timeout = bounded(signal);
    const { token, path, task, source, target, purpose, args, method, body } = request;
    return protectedCall(timeout, async () => {
      requireScope(single(token), 401);
      if (task) requireScope(uuid(task.callId) && uuid(task.taskId), 403);
      const callId = task?.callId ?? crypto.randomUUID();
      if (trace) trace.callId = callId;
      const taskId = task?.taskId;
      const machine = await acquire(timeout);
      requireScope(single(machine) && machine !== token);
      const response = await send(new Request(issue, {
        ...options, method: 'POST', signal: AbortSignal.any([timeout, AbortSignal.timeout(5000)]),
        headers: { authorization: 'Bearer ' + credential, 'X-Nexus-Subject-Proof': machine,
          'X-Nexus-Upstream-Proof': token, 'content-type': 'application/json' },
        body: JSON.stringify({
          schemaVersion: '1.0', mode: task ? 'onBehalfTask' : 'delegated',
          source: operation('Assistant', source, sourceRevision), target: operation('File', target, targetRevision),
          call: { callId, purpose, taskId, ...args },
        }),
      }));
      const receipt = await authorized(response);
      const proof = response.headers.get('X-Nexus-Delegation-Proof');
      const { chainId, expiresAt } = receipt;
      const lifetime = typeof expiresAt === 'string' ? Date.parse(expiresAt) - Date.now() : NaN;
      requireScope(single(proof) && proof !== token && proof !== machine && single(chainId) &&
        lifetime > 0 && lifetime <= 60000 && isDeepStrictEqual(receipt, { callId, chainId, expiresAt }));
      timeout.throwIfAborted();
      const result = await send(new Request(file.href + path, {
        ...options, signal: timeout, method, body: body && JSON.stringify(body),
        headers: { authorization: 'Bearer ' + machine, 'X-Nexus-Upstream-Proof': proof, 'X-Nexus-Call-Id': callId,
          ...(body && { 'content-type': 'application/json' }), ...(taskId && { 'X-Nexus-Task-Id': taskId }),
          ...(target === 'FileAttachment.Check' && { 'X-Nexus-Purpose': purpose }) },
      }));
      const { headers, status } = result;
      requireScope(!headers.has('location') && !headers.has('content-range') &&
        (target === 'FileAttachment.Original' || !headers.has('content-disposition')));
      if (Object.hasOwn(failures, status)) {
        const error = await json(result, 4096, status);
        const failure = status as keyof typeof failures;
        requireScope(single(error.correlationId) && isDeepStrictEqual(error,
          { correlationId: error.correlationId, code: failures[failure] }));
        requireScope(failure !== 422 || target === 'FileStatistics.Input');
        throw new ScopeError(failure);
      }
      return parse(result);
    });
  };
}

export async function empty(result: Response) {
  requireScope(result.status === 204 && !result.body);
}

export async function bytes(result: Response, type: string, limit: number) {
  requireScope(result.status === 200 && result.body && result.headers.get('content-type') === type);
  const chunks = [];
  let size = 0;
  for await (const chunk of result.body) {
    size += chunk.length;
    requireScope(size <= limit);
    chunks.push(chunk);
  }
  requireScope(size && (!result.headers.has('content-length') || Number(result.headers.get('content-length')) === size));
  return Buffer.concat(chunks);
}
