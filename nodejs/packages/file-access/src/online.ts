import { randomUUID } from 'node:crypto';
import { endpoint, json } from './iam.js';
import { id, proof, type Version } from './validation.js';

type Session = Readonly<{ userToken: string; selection: readonly Version[] }>;
type Job = Readonly<{ taskId: string; callId: string; proof: string; selection: readonly Version[] }>;
type Token = (signal: AbortSignal) => Promise<string>;
type Transport = (request: Request) => Promise<Response>;
type Config = Readonly<{
  authority: string; file: string; credential: string; sourceRevision: string; targetRevision: string;
}>;
type Operation = 'Content' | 'Check' | 'Metadata';

function single(value: unknown): value is string {
  return proof(value) && !value.includes(',');
}

// Only the trusted host supplies the current, authorized selection and the File-audience token source.
export function onlineFileReader(config: Config, token: Token, send: Transport = fetch) {
  return reader<Session>(config, token, send, false);
}

export function workerFileReader(config: Config, token: Token, send: Transport = fetch) {
  return reader<Job>(config, token, send, true);
}

function reader<S extends Session | Job>(config: Config, token: Token, send: Transport, worker: boolean) {
  const source = worker ? 'FileQa.Run' : 'FileQa.DelegateQa';
  const { credential, sourceRevision, targetRevision } = config;
  const issue = endpoint(config.authority, '/authorization/v1/file-qa-delegations');
  const file = endpoint(config.file, '/internal/file/files/');
  if (!single(credential) || credential.length < 32 || !proof(sourceRevision) || !proof(targetRevision)) {
    throw Error('invalid configuration');
  }
  function operation<T>(kind: Operation, parse: (response: Response, target: Version) => Promise<T>) {
    return async (session: S, target: Version, signal = AbortSignal.timeout(30000)) => {
      const { fileId, versionId } = target;
      const { selection } = session;
      const job = 'taskId' in session ? session as Job : undefined;
      if (worker !== Boolean(job) || (job && (!id(job.taskId) || !id(job.callId)))) return null;
      const userToken = 'userToken' in session ? session.userToken : session.proof;
      if (!single(userToken) || !id(fileId) || !id(versionId) || Object.keys(target).length !== 2 ||
          !selection.some(x => x.fileId === fileId && x.versionId === versionId)) return null;
      const timeout = AbortSignal.any([signal, AbortSignal.timeout(30000)]);
      const api = 'FileRead.' + kind;
      const callId = job?.callId ?? randomUUID();
      const common = { redirect: 'error', credentials: 'omit', cache: 'no-store' } as const;
      try {
        timeout.throwIfAborted();
        const machine = await token(timeout);
        if (!single(machine) || machine === userToken) throw Error();
        const response = await send(new Request(issue, {
          ...common, method: 'POST', signal: AbortSignal.any([timeout, AbortSignal.timeout(5000)]),
          headers: {
            'content-type': 'application/json', authorization: 'Bearer ' + credential,
            'X-Nexus-Subject-Proof': machine, 'X-Nexus-Upstream-Proof': userToken,
          },
          body: JSON.stringify({
            schemaVersion: '1.0', mode: worker ? 'onBehalfTask' : 'delegated',
            source: { application: 'Assistant', api: source, operation: source, revision: sourceRevision },
            target: { application: 'File', api, operation: api, revision: targetRevision },
            call: { callId, taskId: job?.taskId, purpose: 'qa', fileId, versionId, requireCurrent: false },
          }),
        }));
        if ([401, 403].includes(response.status)) {
          await response.body?.cancel();
          return null;
        }
        const receipt = await json(response);
        const upstream = response.headers.get('X-Nexus-Delegation-Proof');
        const { chainId, expiresAt } = receipt;
        const remaining = typeof expiresAt === 'string' ? Date.parse(expiresAt) - Date.now() : NaN;
        if (!single(upstream) || upstream === userToken || upstream === machine || !single(chainId) ||
            !(remaining > 0 && remaining <= 60000) || receipt.callId !== callId || Object.keys(receipt).length !== 3) throw Error();
        timeout.throwIfAborted();
        const path = fileId + '/versions/' + versionId + '/qa/' + kind.toLowerCase() + '?requireCurrent=false';
        const reply = await send(new Request(new URL(path, file), {
          ...common, method: kind === 'Check' ? 'POST' : 'GET', signal: timeout,
          headers: {
            authorization: 'Bearer ' + machine, 'X-Nexus-Upstream-Proof': upstream, 'X-Nexus-Call-Id': callId,
            ...(job && { 'X-Nexus-Task-Id': job.taskId }),
          },
        }));
        if ([401, 403, 404].includes(reply.status)) {
          await reply.body?.cancel();
          return null;
        }
        if (reply.headers.has('location') || reply.headers.has('content-disposition')) throw Error();
        timeout.throwIfAborted();
        return { callId, chainId, value: await parse(reply, { fileId, versionId }) };
      } catch {
        throw Error('File unavailable');
      }
    };
  }

  return {
    content: operation('Content', async response => {
      if (response.status !== 200 || !response.body ||
          response.headers.get('content-type') !== 'application/octet-stream') throw Error();
      return response.body;
    }),
    check: operation('Check', async response => {
      if (response.status !== 204 || response.body) throw Error();
      return true;
    }),
    metadata: operation('Metadata', async (response, target) => {
      const data = await json(response);
      const { fileName, type, version } = data;
      if (Object.keys(data).length !== 5 || data.fileId !== target.fileId || data.versionId !== target.versionId ||
          typeof fileName !== 'string' || !fileName.trim() || typeof type !== 'string' || !type.trim() ||
          typeof version !== 'number' || !Number.isSafeInteger(version) || version < 1) throw Error();
      return { ...target, fileName, version, type };
    }),
  };
}
