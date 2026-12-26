import type { FastifyInstance } from 'fastify';
import { isDeepStrictEqual } from 'node:util';

interface Settings {
  authority: string;
  revision: string;
  clientId: string;
  credential: string;
}

const uuid = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/;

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
    if (response.status === 401 || response.status === 403) {
      await response.body?.cancel();
      return false;
    }
    if (response.status !== 200 || !response.body) throw Error();
    const chunks = [];
    let size = 0;
    for await (const chunk of response.body) {
      size += chunk.byteLength;
      if (size > 65536) throw Error();
      chunks.push(chunk);
    }
    const body = JSON.parse(Buffer.concat(chunks).toString('utf8'));
    const { subject, decisionId, snapshot } = body;
    const { subjectId, assignments: [{ roleId, sourceId }] } = subject;
    const claims = JSON.parse(Buffer.from(token.split('.')[1]!, 'base64url').toString('utf8'));
    if (!uuid.test(subjectId) || !uuid.test(roleId) || !sourceId || !decisionId || !snapshot ||
        claims.sub !== 'machine:' + subjectId || claims.machine_client !== clientId ||
        !isDeepStrictEqual(body, {
          schemaVersion: '1.0', stage: 'service', mode: 'machine', entry, decisionId, snapshot,
          subject: { subjectId, kind: 'service', clientId, assignments: [{
            roleId, sourceId, source: 'machine', organizationId: null, feature, resource: 'QaTask',
            action: 'Read', purpose: 'verify', boundary: 'global', mandatory: { type: 'all' }, fields: {},
          }] },
        })) throw Error();
    return true;
  }

  app.register(async internal => {
    internal.removeAllContentTypeParsers();
    internal.addContentTypeParser('application/json', { parseAs: 'string', bodyLimit: 8192 }, (_, raw, done) => {
      try {
        const body = JSON.parse(String(raw));
        // Count object keys before and after parsing so a duplicate cannot be silently overwritten.
        const keys = (json: string) => json.match(/"(?:[^"\\]|\\.)*"\s*:/g)?.length;
        if (keys(String(raw)) !== keys(JSON.stringify(body))) throw Error();
        done(null, body);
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
      if (!uuid.test(taskId) || req.url !== '/internal/ai/file-tasks/' + taskId + '/verify') return deny(400, 'Request');
      try {
        if (!await authorize(token)) return deny(403, 'Operation');
        if (!await verify(taskId, req.body)) return deny(404, 'NotFound');
        return reply.code(204).send();
      } catch { return deny(503, 'Unavailable'); }
    });
  });
}
