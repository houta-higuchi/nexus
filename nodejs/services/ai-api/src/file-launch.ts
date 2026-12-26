import { isDeepStrictEqual } from 'node:util';
import type { FastifyInstance, FastifyRequest } from 'fastify';
import { fileUuid, isFileLaunch, type openFileLaunches } from '@nexus/assistant-core';
import { machineToken, onlineFileReader, type Version } from '@nexus/file-access';
import { assistantSession } from './session.js';

type Settings = {
  store: ReturnType<typeof openFileLaunches>;
  authority: string; issuer: string; file: string; revision: string; fileRevision: string;
  site: string; target: string; caller: string; callerRole: string;
  online: { credential: string; clientId: string; secret: string };
};
const plain = { read: 'plain', permissions: [] };
const write = { read: 'hidden', permissions: ['write'] };
const contracts = {
  Issue: { resource: 'QaLaunch', action: 'Create', purpose: 'launch',
    fields: { assistantId: write, items: write, launchId: plain, expiresAt: plain } },
  Redeem: { resource: 'QaConversation', action: 'Create', purpose: 'redeem',
    fields: { launchId: write, temporary: write, conversationId: plain } },
  Read: { resource: 'QaConversation', action: 'Read', purpose: 'history',
    fields: { conversationId: plain, assistantId: plain, temporary: plain, mode: plain, launchFiles: plain, turns: plain } },
};
type Action = keyof typeof contracts;

function parse(raw: string) {
  const body = JSON.parse(raw);
  const count = (json: string) => json.match(/"(?:[^"\\]|\\.)*"\s*:/g)?.length;
  if (count(raw) !== count(JSON.stringify(body))) throw Error();
  return body;
}

export function registerFileLaunches(app: FastifyInstance, settings: Settings) {
  const { authority, revision, store, online, issuer, target, site, caller, callerRole } = settings;
  const gateway = new URL(authority);
  if (gateway.protocol !== 'https:' || gateway.href !== gateway.origin + '/' ||
    [site, target, online.credential].some(key => key.length < 32) ||
    new Set([site, target, online.credential]).size !== 3 || !fileUuid(callerRole) || !caller) throw Error('启动配置无效');
  const session = assistantSession(issuer);
  const reader = onlineFileReader({
    authority, file: settings.file, sourceRevision: revision, targetRevision: settings.fileRevision,
    credential: online.credential,
  }, machineToken({ ...online, origin: issuer, targetApplication: 'File' }));

  async function authorize(req: FastifyRequest, action: Action, token: string) {
    const api = 'FileQa.' + action;
    const entry = { application: 'Assistant', api, operation: api, revision };
    const internal = action === 'Issue';
    const upstream = req.headers['x-nexus-upstream-proof'];
    const callId = req.headers['x-nexus-call-id'];
    if (req.headers['x-nexus-operation'] !== undefined && req.headers['x-nexus-operation'] !== api ||
        Object.keys(req.headers).some(h => h.startsWith('x-nexus-task-') ||
          ['x-nexus-delegation-proof', 'x-nexus-subject-proof', 'x-nexus-user'].includes(h))) return null;
    if (internal ? req.headers.cookie || !fileUuid(callId) || typeof upstream !== 'string' || !/^[^\s,]+$/.test(upstream)
      : upstream !== undefined || callId !== undefined) return null;
    const user = internal ? null : await session(token);
    if (!internal && !user?.permissions.includes('Assistant.Access')) return null;
    const expected = {
      schemaVersion: '1.0', stage: 'service', mode: internal ? 'delegated' : 'user', entry,
      ...internal && { call: { callId, purpose: 'launch', launch: req.body } },
    };
    const headers = new Headers({
      'Content-Type': 'application/json', authorization: 'Bearer ' + (internal ? target : site),
      'X-Nexus-Subject-Proof': token,
    });
    if (internal) headers.set('X-Nexus-Upstream-Proof', String(upstream));
    const response = await fetch(new URL('/authorization/v1/file-qa-decisions', gateway), {
      method: 'POST', headers, redirect: 'error', cache: 'no-store', signal: AbortSignal.timeout(5000),
      body: JSON.stringify({ ...expected, capabilities: ['fileQaAssignment'] }),
    });
    if (!response.ok || !response.body) {
      await response.body?.cancel();
      if (response.status === 403 || response.status === 401) return null;
      throw Error();
    }
    const chunks = [];
    let size = 0;
    for await (const chunk of response.body) {
      size += chunk.byteLength;
      if (size > 65536) throw Error();
      chunks.push(chunk);
    }
    const data = parse(Buffer.concat(chunks).toString('utf8'));
    const { decisionId, snapshot, subject, service, chainId } = data;
    const ids = new Set<string>();
    function rows(items: {roleId: string; sourceId: string}[], machine: boolean) {
      if (!items.length || machine && items.length !== 1) throw Error();
      return items.map(({ roleId, sourceId }) => {
        if (!fileUuid(roleId) || machine && roleId !== callerRole || typeof sourceId !== 'string' ||
            !sourceId.trim() || ids.has(sourceId)) throw Error();
        ids.add(sourceId);
        return { roleId, sourceId, organizationId: null, feature: 'Assistant.' + api,
          source: machine ? 'machine' : 'global', boundary: machine ? 'global' : 'self',
          mandatory: { type: 'all' }, ...contracts[action] };
      });
    }
    const actor = subject.subjectId;
    if (!fileUuid(actor) || typeof decisionId !== 'string' || !decisionId.trim() ||
        typeof snapshot !== 'string' || !snapshot.trim() || (!internal && user?.sub !== actor)) throw Error();
    if (internal) {
      const claims = JSON.parse(Buffer.from(token.split('.')[1]!, 'base64url').toString('utf8'));
      if (!fileUuid(service.subjectId) || claims.sub !== 'machine:' + service.subjectId ||
          claims.machine_client !== caller || typeof chainId !== 'string' || !chainId.trim()) throw Error();
    }
    if (!isDeepStrictEqual(data, { ...expected, decisionId, snapshot,
      subject: { kind: 'user', subjectId: actor, assignments: rows(subject.assignments, false) },
      ...internal && { chainId, service: { kind: 'service', subjectId: service.subjectId, clientId: caller,
        assignments: rows(service.assignments, true) } },
    })) throw Error();
    return actor;
  }

  app.register(async routes => {
    routes.removeAllContentTypeParsers();
    routes.addContentTypeParser('application/json', { parseAs: 'string', bodyLimit: 65536 }, (_, raw, done) => {
      try { done(null, parse(String(raw))); } catch { done(Error('Request')); }
    });
    routes.setErrorHandler((_, req, reply) => reply.code(400).send({ code: 'Request', correlationId: req.id }));
    const route = (url: string, action: Action) => routes.route({
      method: action === 'Read' ? 'GET' : 'POST', url,
      async handler(req, reply) {
        const deny = (status: number, code: string) => reply.code(status).send({ code, correlationId: req.id });
        const token = /^Bearer ([^\s,]+)$/.exec(req.headers.authorization ?? '')?.[1];
        if (!token || !req.raw.socket || req.protocol !== 'https') return deny(401, 'Subject');
        const body = req.body as { launchId: string; requestId: string; temporary?: boolean };
        const id = (req.params as { conversationId?: string }).conversationId;
        if (req.url !== url.replace(':conversationId', id ?? '') ||
          (action === 'Issue' ? !isFileLaunch(body) : action === 'Read' ? (!fileUuid(id) || req.body !== undefined) :
            !fileUuid(body?.launchId) || !fileUuid(body.requestId) ||
            !Object.keys(body).every(k => ['launchId','requestId','temporary'].includes(k)) ||
            'temporary' in body && typeof body.temporary !== 'boolean')) return deny(400, 'Request');
        try {
          const actor = await authorize(req, action, token);
          if (!actor) return deny(403, 'Operation');
          if (action === 'Issue' && isFileLaunch(req.body))
            return await store.issue(actor, req.body) ?? deny(409, 'Conflict');
          const metadata = async (item: Version) =>
            (await reader.metadata({ userToken: token, selection: [item] }, item))?.value ?? null;
          if (action === 'Redeem')
            return await store.redeem(actor, body.launchId, body.temporary ?? false, metadata) ?? deny(409, 'Reselect');
          return await store.read(actor, id!, metadata) ?? deny(404, 'NotFound');
        } catch { return deny(503, 'Unavailable'); }
      },
    });
    route('/internal/ai/file-launches', 'Issue');
    route('/api/ai/file-qa/launches/redeem', 'Redeem');
    route('/api/ai/file-qa/conversations/:conversationId', 'Read');
  });
}
