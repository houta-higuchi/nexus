import { fileUuid } from '@nexus/assistant-core';
import { decodeFileJson, iamDenial, readFileJson } from '@nexus/file-access';
import type { FastifyInstance } from 'fastify';
import { isDeepStrictEqual } from 'node:util';

interface Settings {
  authority: string;
  revision: string;
  clientId: string;
  credential: string;
}

export function registerFileJobVerification(app: FastifyInstance, settings: Settings,
  verify: (id: string, body: unknown) => Promise<boolean>, send: (request: Request) => Promise<Response> = fetch) {
  const { credential, clientId, revision } = settings;
  const origin = new URL(settings.authority);
  if (origin.protocol !== 'https:' || origin.href !== origin.origin + '/' ||
      !revision || !clientId || credential.length < 32) throw Error('invalid configuration');
  const api = 'FileQa.VerifyTask';
  const feature = 'Assistant.FileQa.VerifyTask';
  const entry = { application: 'Assistant', revision, api, operation: api };

  async function authorize(token: string) {
    const response = await send(new Request(new URL('/authorization/v1/file-qa-decisions', origin), {
      method: 'POST', redirect: 'error', credentials: 'omit', cache: 'no-store', signal: AbortSignal.timeout(5000),
      headers: { 'Content-Type': 'application/json', authorization: 'Bearer ' + credential, 'X-Nexus-Subject-Proof': token },
      body: JSON.stringify({ schemaVersion: '1.0', stage: 'service', mode: 'machine', entry, capabilities: ['fileQaAssignment'] }),
    }));
    const denied = await iamDenial(response);
    if (denied) return denied;
    const body = await readFileJson(response);
    const { subject, decisionId, snapshot } = body;
    const { subjectId, assignments: [{ roleId, sourceId }] } = subject;
    const claims = JSON.parse(Buffer.from(token.split('.')[1]!, 'base64url').toString('utf8'));
    if (!fileUuid(subjectId) || !fileUuid(roleId) || ![sourceId, decisionId, snapshot].every(v => typeof v === 'string' && v.trim()) ||
        claims.sub !== 'machine:' + subjectId || claims.machine_client !== clientId ||
        !isDeepStrictEqual(body, {
          schemaVersion: '1.0', stage: 'service', mode: 'machine', entry, decisionId, snapshot,
          subject: { subjectId, kind: 'service', clientId, assignments: [{
            roleId, sourceId, source: 'machine', organizationId: null, feature, resource: 'QaTask',
            action: 'Read', purpose: 'verify', boundary: 'global', mandatory: { type: 'all' }, fields: {},
          }] },
        })) throw Error();
    return;
  }

  app.register(async internal => {
    internal.removeAllContentTypeParsers();
    internal.addContentTypeParser<Buffer>('application/json', { parseAs: 'buffer', bodyLimit: 8192 }, (_, raw, done) => {
      try {
        done(null, decodeFileJson(raw));
      } catch { done(Error('Request')); }
    });
    internal.setErrorHandler((_, req, reply) => reply.header('cache-control', 'no-store').code(400)
      .send({ code: 'Request', correlationId: req.id }));
    internal.post<{ Params: { taskId: string } }>('/internal/ai/file-tasks/:taskId/verify', async (req, reply) => {
      reply.header('cache-control', 'no-store');
      const deny = (status: number, code: string) => reply.code(status).send({ code, correlationId: req.id });
      const token = /^Bearer ([^\s,]+)$/.exec(req.headers.authorization ?? '')?.[1];
      const { taskId } = req.params;
      if (!token || req.protocol !== 'https' || req.headers.cookie !== undefined ||
          req.raw.rawHeaders.filter(x => x.toLowerCase() === 'authorization').length !== 1 ||
          Object.keys(req.headers).some(x => x.startsWith('x-nexus-'))) return deny(401, 'Subject');
      if (!fileUuid(taskId) || req.url !== '/internal/ai/file-tasks/' + taskId + '/verify') return deny(400, 'Request');
      try {
        const denied = await authorize(token);
        if (denied) return deny(denied === 'Subject' ? 401 : 403, denied);
        if (!await verify(taskId, req.body)) return deny(404, 'NotFound');
        return reply.code(204).send();
      } catch { return deny(503, 'Unavailable'); }
    });
  });
}
