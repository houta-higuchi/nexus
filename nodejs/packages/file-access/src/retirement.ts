import { isDeepStrictEqual } from 'node:util';
import { endpoint, json, machineToken } from './iam.js';
import { id, proof, type Version } from './validation.js';

type Config = Readonly<{
  tenant: string; authority: string; issuer: string; origin: string; revision: string;
  clientId: string; secret: string; admission: string; data: string;
}>;

export function retirementAuthority(config: Config, send: (request: Request) => Promise<Response> = fetch) {
  const { issuer, authority, origin, clientId, secret, revision, tenant, admission, data } = config;
  const credentials = [secret, admission, data];
  if (!tenant.trim() || !proof(revision) || new Set(credentials).size !== 3 ||
      !credentials.every(x => proof(x) && x.length >= 32)) throw Error('清理绑定无效');
  const machine = { clientId, secret, origin: issuer };
  const worker = machineToken({ ...machine, targetApplication: 'Assistant' }, send);
  const file = machineToken({ ...machine, targetApplication: 'File' }, send);
  const confirmation = endpoint(origin, '/internal/file/version-retirements/check');
  async function post(url: URL, token: string, body: object, signal: AbortSignal, headers?: Record<string, string>) {
    signal.throwIfAborted();
    const response = await send(new Request(url, {
      method: 'POST', body: JSON.stringify(body), headers: {
        'Content-Type': 'application/json', Authorization: 'Bearer ' + token, ...headers,
      },
      redirect: 'error', credentials: 'omit', cache: 'no-store', signal: AbortSignal.any([signal, AbortSignal.timeout(5000)]),
    }));
    return { result: await json(response, true), headers: response.headers };
  }
  async function authorize(taskId: string, scope: string, signal: AbortSignal) {
    if (!id(taskId) || scope !== tenant) throw Error('清理范围无效');
    const subjectProof = { 'X-Nexus-Subject-Proof': await worker(signal) };
    const task = 'FileQa.Cleanup';
    const application = 'Assistant';
    const common = { schemaVersion: '1.0', mode: 'machine', stage: 'task' };
    const { result, headers } = await post(endpoint(authority, '/authorization/v1/decisions'), admission,
      { ...common, application, api: task, operation: task, revision, capabilities: [] }, signal,
      { ...subjectProof, 'X-Nexus-Task-Id': taskId });
    const subjectId = headers.get('X-Nexus-Task-Actor');
    if (!id(subjectId) || headers.get('X-Nexus-Task-Id') !== taskId || !proof(result.decisionId) ||
        !proof(result.snapshot) || !isDeepStrictEqual(result, {
          schemaVersion: '1.0', stage: 'task', api: task, operation: task, revision,
          decisionId: result.decisionId, snapshot: result.snapshot, plans: [],
        })) throw Error('清理任务未获准');
    const operation = 'FileQa.Retire';
    const entry = { application, api: operation, operation, revision };
    const { result: decision } = await post(endpoint(authority, '/authorization/v1/file-qa-decisions'), data,
      { ...common, entry, taskId, capabilities: ['fileQaAssignment'] }, signal, subjectProof);
    const { decisionId, snapshot } = decision;
    const { sourceId, roleId } = (decision.subject as { assignments: { sourceId: string; roleId: string }[] }).assignments[0]!;
    const plain = { read: 'plain', permissions: [] };
    if (!proof(decisionId) || !proof(snapshot) || !proof(sourceId) || !id(roleId) ||
        !isDeepStrictEqual(decision, { ...common, entry, taskId, decisionId, snapshot,
          subject: { subjectId, kind: 'service', clientId, assignments: [{
            source: 'machine', sourceId, roleId, organizationId: null, feature: operation, resource: 'Disclosure',
            action: 'Delete', purpose: operation, boundary: 'global', mandatory: { type: 'all' },
            fields: { fileId: plain, versionId: plain },
          }] },
        })) throw Error('清理用途未获准');
  }
  async function check({ fileId, versionId }: Version, signal: AbortSignal) {
    if (!id(fileId) || !id(versionId)) throw Error('版本无效');
    return (await post(confirmation, await file(signal), { fileId, versionId }, signal)).result;
  }
  return { authorize, check };
}
