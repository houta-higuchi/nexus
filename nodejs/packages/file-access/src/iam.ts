import { isDeepStrictEqual } from 'node:util';
import { id, proof } from './validation.js';

export type TaskRecord = Readonly<{ actor: string; taskId: string; proof: string }>;
type Transport = (request: Request) => Promise<Response>;
type Executor = Readonly<{
  origin: string;
  credential: string;
  application: string;
  api: string;
  operation: string;
  revision: string;
}>;

export function endpoint(origin: string, path: string) {
  const url = URL.parse(origin);
  if (!url || url.protocol !== 'https:' || url.username || url.password ||
      url.pathname !== '/' || url.search || url.hash) throw Error('invalid configuration');
  return new URL(path, url);
}

// 只处理小型准入响应。分块、压缩传输也以实际读取的字节数为限。
export async function json(response: Response, maxBytes = 65536, expected = 200) {
  if (response.status !== expected || !response.body ||
      !/^application\/json(?:;|$)/i.test(response.headers.get('content-type') ?? '')) {
    await response.body?.cancel();
    throw Error('IAM unavailable');
  }
  const chunks = [];
  let size = 0;
  for await (const chunk of response.body) {
    size += chunk.length;
    if (size > maxBytes) throw Error('IAM unavailable');
    chunks.push(chunk);
  }
  return decodeFileJson(Buffer.concat(chunks));
}

// 调用方在流式读取时限制大小，再拒绝无效编码和各层重复键。
export function decodeFileJson(bytes: Uint8Array) {
  const raw = new TextDecoder('utf-8', { fatal: true }).decode(bytes);
  const value = JSON.parse(raw);
  const keys = (text: string) => text.match(/"(?:[^"\\]|\\.)*"\s*:/g)?.length;
  if (keys(raw) !== keys(JSON.stringify(value))) throw Error('响应字段不唯一');
  return value;
}

export async function iamDenial(response: Response) {
  if (response.status === 200) return;
  const { status } = response;
  const body = await json(response, 65536, status);
  if (Object.keys(body).length === 2 && typeof body.correlationId === 'string' && body.correlationId.trim()) {
    if (status === 401 && body.code === 'Subject') return 'Subject';
    if (status === 403 && body.code === 'Operation') return 'Operation';
  }
  throw Error('IAM unavailable');
}

function taskDecision(config: Executor, send: Transport, stage: 'service' | 'task') {
  const { origin, credential, application, api, operation, revision } = config;
  const url = endpoint(origin, '/authorization/v1/decisions');
  if (![credential, application, api, operation, revision].every(proof) || credential.length < 32) {
    throw Error('invalid configuration');
  }
  return async (taskId: string, relation: string, signal: AbortSignal) => {
    if (!id(taskId) || !proof(relation)) return null;
    try {
      const response = await send(new Request(url, {
        method: 'POST', redirect: 'error', credentials: 'omit',
        signal: AbortSignal.any([signal, AbortSignal.timeout(5000)]),
        headers: {
          'Content-Type': 'application/json',
          Authorization: 'Bearer ' + credential,
          'X-Nexus-Subject-Proof': relation,
          'X-Nexus-Task-Id': taskId,
        },
        body: JSON.stringify({
          schemaVersion: '1.0', application, api, operation, revision,
          stage, mode: stage === 'task' ? 'onBehalfTask' : 'user', capabilities: [],
        }),
      }));
      if (await iamDenial(response)) return null;
      const decision = await json(response);
      const actor = response.headers.get('X-Nexus-Task-Actor');
      if (Object.keys(decision).length !== 8 || decision.schemaVersion !== '1.0' ||
          decision.stage !== stage || decision.api !== api || decision.operation !== operation ||
          decision.revision !== revision || !proof(decision.decisionId) || !proof(decision.snapshot) ||
          !Array.isArray(decision.plans) || decision.plans.length ||
          !id(actor) ||
          response.headers.get('X-Nexus-Task-Id') !== taskId) throw Error('IAM unavailable');
      return { actor, taskId, proof: response.headers.get('X-Nexus-Task-Proof') };
    } catch {
      throw Error('IAM unavailable');
    }
  };
}

export function taskSubmitter(config: Executor, send: Transport = fetch) {
  const decide = taskDecision(config, send, 'service');
  return async (taskId: string, userToken: string, signal = AbortSignal.timeout(5000)): Promise<TaskRecord | null> => {
    const result = await decide(taskId, userToken, signal);
    if (!result) return null;
    if (!proof(result.proof)) throw Error('IAM unavailable');
    return { actor: result.actor, taskId, proof: result.proof };
  };
}

export function taskExecutor(config: Executor, send: Transport = fetch) {
  const decide = taskDecision(config, send, 'task');
  return async ({ actor, taskId, proof: relation }: TaskRecord, signal: AbortSignal) => {
    if (!id(actor)) return null;
    const result = await decide(taskId, relation, signal);
    if (!result) return null;
    if (result.actor !== actor || result.proof !== null) throw Error('IAM unavailable');
    return { actor, taskId };
  };
}

export function machineToken(config: Readonly<{
  origin: string;
  clientId: string;
  secret: string;
  targetApplication: string;
}>, send: Transport = fetch) {
  const { origin, clientId, secret, targetApplication } = config;
  const url = endpoint(origin, '/connect/token');
  if (![clientId, secret, targetApplication].every(proof)) throw Error('invalid configuration');
  return async (signal?: AbortSignal) => {
    const timeout = AbortSignal.timeout(5000);
    try {
      const response = await send(new Request(url, {
        method: 'POST', redirect: 'error', credentials: 'omit',
        signal: signal ? AbortSignal.any([signal, timeout]) : timeout,
        body: new URLSearchParams({
          grant_type: 'client_credentials', client_id: clientId, client_secret: secret,
          target_application: targetApplication,
        }),
      }));
      const token = await json(response);
      if (typeof token.token_type !== 'string' || token.token_type.toLowerCase() !== 'bearer' ||
          !proof(token.access_token) || 'error' in token) throw Error('IAM unavailable');
      return token.access_token;
    } catch {
      throw Error('IAM unavailable');
    }
  };
}

// IAM 33 源端。证明只适用于登记的单条记录。目标仍须复核调用链、实际归属、字段和版本许可。
export function delegatedRead(config: Executor & Readonly<{
  resource: string; purpose: string; field: string;
}>, send: Transport = fetch) {
  const { origin, credential, application, api, operation, revision, resource, purpose, field } = config;
  const url = endpoint(origin, '/authorization/v1/decisions');
  if (![credential, application, api, operation, revision, resource, purpose, field].every(proof) ||
      credential.length < 32) throw Error('invalid configuration');
  return async ({ actor, record, userToken, machineToken }: Readonly<{
    actor: string; record: string; userToken: string; machineToken: string;
  }>, signal = AbortSignal.timeout(5000)) => {
    if (!id(actor) || !id(record) || !proof(userToken) || !proof(machineToken)) return null;
    const timeout = AbortSignal.any([signal, AbortSignal.timeout(5000)]);
    try {
      timeout.throwIfAborted();
      const response = await send(new Request(url, {
        method: 'POST', redirect: 'error', credentials: 'omit', signal: timeout,
        headers: {
          'Content-Type': 'application/json', Authorization: 'Bearer ' + credential,
          'X-Nexus-Subject-Proof': machineToken, 'X-Nexus-Upstream-Proof': userToken,
          'X-Nexus-Record-Id': record.toLowerCase(),
        },
        body: JSON.stringify({
          schemaVersion: '1.0', application, api, operation, revision,
          stage: 'service', mode: 'delegated', capabilities: ['comparison'],
        }),
      }));
      if ([401, 403, 409].includes(response.status)) {
        await response.body?.cancel();
        return null;
      }
      const decision = await json(response);
      timeout.throwIfAborted();
      const token = response.headers.get('X-Nexus-Delegation-Proof');
      const { snapshot, decisionId } = decision;
      if (!proof(token) || token.includes(',') || !proof(snapshot) || !proof(decisionId)) throw Error();
      const conditions = [
        { type: 'all' }, { type: 'comparison', field: 'owner', operator: 'eq', binding: 'actor' },
      ];
      const matches = conditions.some(condition => isDeepStrictEqual(decision, {
        schemaVersion: '1.0', decisionId, snapshot, api, operation, revision, stage: 'service',
        plans: [{
          resource, action: 'Read', purpose,
          mandatory: { type: 'comparison', field: 'id', operator: 'eq', binding: 'record' },
          bindings: {
            record: { type: 'id', values: [record.toLowerCase()] },
            actor: { type: 'id', values: [actor.toLowerCase()] },
          },
          branches: [{ id: 'read', condition, fields: { [field]: { read: 'plain', permissions: [] } } }],
        }],
      }));
      if (!matches) throw Error();
      return { actor, proof: token };
    } catch {
      throw Error('IAM unavailable');
    }
  };
}
