import { isDeepStrictEqual } from 'node:util';
import type { FastifyInstance, FastifyRequest } from 'fastify';
import { AccessDenied, fileAccess, HiddenVersion, Recheck, isTextSource, type Answers } from './file-answer.js';
import { prepareDisclosure, selectedEvidence, submitFileQuestion, InvalidFileQuestion, NotReady, Reanalyze, fileUuid, isFileLaunch, type VerifiedClaim, type openFileJobs, type openFileLaunches } from '@nexus/assistant-core';
import { pdfTextRevision } from '@nexus/knowledge-core';
import { decodeFileJson, iamDenial, readFileJson, machineToken, onlineFileReader, taskSubmitter, type Version } from '@nexus/file-access';
import { assistantSession } from './session.js';

class SubjectDenied extends Error {}

type Settings = {
  answers?: Answers;
  tasks?: { jobs: ReturnType<typeof openFileJobs>; submit: string };
  store: ReturnType<typeof openFileLaunches>;
  authority: string; issuer: string; file: string; revision: string; fileRevision: string;
  site: string; target: string; caller: string; callerRole: string;
  online: { credential: string; clientId: string; secret: string };
};
const plain = { read: 'plain', permissions: [] };
const write = { read: 'hidden', permissions: ['write'] };
const local = (purpose: string, fields = { scope: plain, content: plain } as Record<string, typeof plain | typeof write>) =>
  ({ resource: 'QaConversation', action: purpose === 'FileQa.Publish' ? 'Create' : 'Read', purpose, fields });
const metered = { read: 'plain', permissions: ['write'] };
const derive = (purpose: 'reuse' | 'analyze') => ({
  resource: 'QaConversation', action: 'Create', purpose,
  fields: { parentMessageId: write, runId: plain, inputMessageId: plain },
});
export const contracts = {
  Regenerate: derive('reuse'),
  Reanalyze: derive('analyze'),
  Latest: { resource: 'QaConversation', action: 'Create', purpose: 'latest',
    fields: { fileId: write, conversationId: plain } },
  Ask: { resource: 'QaConversation', action: 'Create', purpose: 'ask',
    fields: { text: write, scope: write, editMessageId: write, parentMessageId: write, runId: plain, inputMessageId: plain } },
  Search: local('search', { conversationId: plain, title: { read: 'plain', permissions: ['filter'] },
    text: { read: 'hidden', permissions: ['filter'] }, snippet: plain, updatedAt: { read: 'plain', permissions: ['sort'] },
    pinned: { read: 'plain', permissions: ['sort'] }, archived: plain, branch: plain }),
  Tasks: local('tasks', { runId: plain, conversationId: plain, text: plain, state: plain, unread: plain,
    retryable: plain, stage: plain, reason: plain, result: plain, createdAt: { read: 'hidden', permissions: ['sort'] } }),
  Ack: { resource: 'QaConversation', action: 'Edit', purpose: 'receipt', fields: { unread: write } },
  Steer: { resource: 'QaConversation', action: 'Edit', purpose: 'steer', fields: { text: write, commandId: plain } },
  Cancel: { resource: 'QaConversation', action: 'Edit', purpose: 'cancel', fields: { commandId: plain } },
  RunRead: local('snapshot', { snapshot: plain }),
  Events: local('replay', { sequence: plain, event: plain, data: plain }),
  Download: local('download', { fileName: plain, content: plain }),
  Preview: local('preview', { lines: plain, pageImage: plain }),
  Evidence: local('evidence', { evidenceId: plain, source: plain, locator: plain, excerpt: plain }),
  Meter: { resource: 'Disclosure', action: 'Edit', purpose: 'FileQa.Meter', fields: { positions: metered, count: metered } },
  Parse: local('FileQa.Parse'),
  Retrieve: local('FileQa.Retrieve'),
  Expand: local('FileQa.Expand'),
  Tool: local('FileQa.Tool'),
  Rerank: local('FileQa.Rerank', { scope: plain, candidates: plain, context: plain }),
  Model: local('FileQa.Model', { scope: plain, candidates: plain, context: plain }),
  Publish: local('FileQa.Publish', { segments: write, evidence: write }),
  Issue: { resource: 'QaLaunch', action: 'Create', purpose: 'launch',
    fields: { assistantId: write, items: write, launchId: plain, expiresAt: plain } },
  Redeem: { resource: 'QaConversation', action: 'Create', purpose: 'redeem',
    fields: { launchId: write, temporary: write, conversationId: plain } },
  Delete: { resource: 'QaConversation', action: 'Delete', purpose: 'conversation', fields: {} },
  Read: { resource: 'QaConversation', action: 'Read', purpose: 'history',
    fields: { conversationId: plain, assistantId: plain, temporary: plain, mode: plain, launchFiles: plain, turns: plain } },
};
type Action = keyof typeof contracts;

export function registerFileLaunches(app: FastifyInstance, settings: Settings) {
  const { authority, revision, store, online, issuer, target, site, caller, callerRole } = settings;
  const tasks = settings.tasks;
  const accept = tasks && taskSubmitter({ origin: authority, revision, application: 'Assistant',
    api: 'FileQa.Run', operation: 'FileQa.Run', credential: tasks.submit });
  const gateway = new URL(authority);
  if (gateway.protocol !== 'https:' || gateway.href !== gateway.origin + '/' ||
    [site, target, online.credential].some(key => key.length < 32) ||
    new Set([site, target, online.credential]).size !== 3 || !fileUuid(callerRole) || !caller) throw Error('启动配置无效');
  const session = assistantSession(issuer);
  const reader = onlineFileReader({
    authority, file: settings.file, sourceRevision: revision, targetRevision: settings.fileRevision,
    credential: online.credential,
  }, machineToken({ ...online, origin: issuer, targetApplication: 'File' }));

  async function authorize(req: FastifyRequest, action: Action, token: string, entryAction = action) {
    const api = 'FileQa.' + action;
    const entry = { application: 'Assistant', api, operation: api, revision };
    const internal = action === 'Issue';
    const upstream = req.headers['x-nexus-upstream-proof'];
    const callId = req.headers['x-nexus-call-id'];
    if (req.headers['x-nexus-operation'] !== undefined && req.headers['x-nexus-operation'] !== 'FileQa.' + entryAction ||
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
    const denied = await iamDenial(response);
    if (denied === 'Subject') throw new SubjectDenied();
    if (denied) return null;
    const data = await readFileJson(response);
    const { decisionId, snapshot, subject, service, chainId } = data;
    const ids = new Set<string>();
    function rows(items: {roleId: string; sourceId: string}[], machine: boolean) {
      if (!items.length || machine && items.length !== 1) throw Error();
      return items.map(({ roleId, sourceId }) => {
        if (!fileUuid(roleId) || machine && roleId !== callerRole || typeof sourceId !== 'string' ||
            !sourceId.trim() || ids.has(sourceId)) throw Error();
        ids.add(sourceId);
        return { roleId, sourceId, organizationId: null, feature: contracts[action].purpose === api ? api : 'Assistant.' + api,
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
    routes.addContentTypeParser<Buffer>('application/json', { parseAs: 'buffer', bodyLimit: 65536 }, (_, raw, done) => {
      try { done(null, decodeFileJson(raw)); } catch { done(Error('Request')); }
    });
    routes.setErrorHandler((_, req, reply) => reply.code(400).send({ code: 'Request', correlationId: req.id }));
    type Body = { fileId: string; launchId: string; requestId: string; temporary?: boolean; action?: string; text: string; intent?: string };
    type Input = { body: Body; q: string; query: object; id?: string; runId?: string; evidenceId?: string };
    type Select = (input: Input) => Action | false | undefined;
    const route = (method: 'POST' | 'GET' | 'DELETE', url: string, select: Select, submitting = false) => routes.route({
      method, url,
      exposeHeadRoute: false,
      async handler(req, reply) {
        reply.header('cache-control', 'no-store');
        const deny = (status: number, code: string) => reply.code(status).send({ code, correlationId: req.id });
        const token = /^Bearer ([^\s,]+)$/.exec(req.headers.authorization ?? '')?.[1];
        if (!token || !req.raw.socket || req.protocol !== 'https') return deny(401, 'Subject');
        const body = req.body as Body;
        const { conversationId: id, runId, evidenceId } = req.params as Record<string, string>;
        const expectedUrl = url.replace(':conversationId', id ?? '').replace(':runId', runId ?? '')
          .replace(':evidenceId', evidenceId ?? '');
        const { q = '' } = req.query as { q?: string };
        const action = select({ body, q, query: req.query as object, id, runId, evidenceId });
        if (!action || (action === 'Search' ? req.url.split('?')[0] : req.url) !== expectedUrl)
          return deny(400, 'Request');
        try {
          const actor = await authorize(req, action, token);
          if (!actor) return deny(403, 'Operation');
          if (action === 'Issue' && isFileLaunch(req.body))
            return await store.issue(actor, req.body) ?? deny(409, 'Conflict');
          const metadata = async (item: Version) =>
            (await reader.metadata({ userToken: token, selection: [item] }, item))?.value ?? null;
          const { answers } = settings;
          const permit = (op: Action) => authorize(req, op, token, action);
          const fixed = fileAccess(reader, token, actor, store.tenant, permit);
          const current = fileAccess(reader, token, actor, store.tenant, permit, true);
          const delivered = (runs: string[]) => {
            if (runs.length) reply.raw.once('finish', () => {
              if (reply.raw.statusCode === 200)
                void store.delivered(actor, runs).catch(() => req.log.warn('首次交付未确认，保留当前版条件'));
            });
          };
          // Only routed, authorized response fields participate. Never reserve on submission or a skipped frame.
          const disclose = async (turns: { runId: string; segments: VerifiedClaim[] }[], citation?: string) => {
            const delivery = await prepareDisclosure(store, actor, turns, answers?.excerpts, permit, citation);
            if (!delivery) return;
            const response = reply.raw;
            if (response.destroyed) {
              await delivery.finish('unsent');
              return;
            }
            const settle = (outcome: 'sent' | 'unsent') => {
              // A failed settlement keeps its durable reservation. Never guess that a partial write was safe.
              void delivery.finish(outcome).catch(() => req.log.warn('披露预占待核实'));
            };
            response.once('finish', () => settle(response.statusCode === 200 ? 'sent' : 'unsent'));
            response.once('close', () => { if (!response.headersSent) settle('unsent'); });
            return delivery.excerpt;
          };
          if (action === 'Tasks' || action === 'Search') {
            if (!answers) return deny(403, 'Operation');
            const visible = async (items: Version[], requireCurrent = false) => {
              if (requireCurrent) {
                for (const item of items) {
                  if (!await reader.check({ userToken: token, selection: items, requireCurrent }, item)) return false;
                }
                return true;
              }
              try { await fixed.check(items); return true; }
              catch (error) { if (error instanceof AccessDenied) return false; throw error; }
            };
            if (action === 'Search') return await store.search(actor, q, visible);
            if (!tasks) return deny(403, 'Operation');
            return await tasks.jobs.notifications(store, actor, visible);
          }
          if (action === 'Redeem') {
            const result = await store.redeem(actor, body.launchId, body.temporary ?? false, metadata);
            if (!result) return deny(409, 'Reselect');
            if (answers?.prepare && await permit('Read') === actor && await permit('Ask') === actor) {
              const view = await store.read(actor, result.conversationId, metadata);
              if (!view) return deny(409, 'Reselect');
              await fixed.prepare(answers, view.launchFiles);
            }
            return result;
          }
          if (id) {
            if (action === 'Delete') {
              const deleted = await store.remove(actor, id, metadata);
              if (deleted === 'busy') return deny(409, 'Conflict');
              return deleted ? reply.code(204).send() : deny(404, 'NotFound');
            }
            if (action === 'Latest' && (!tasks || !answers || await permit('Read') !== actor)) return deny(403, 'Operation');
            let latest = false;
            let pendingRuns: string[] = [];
            const view = await store.read(actor, id, metadata, runs => { latest = true; pendingRuns = runs; });
            const access = latest && (submitting || action === 'Read' && (pendingRuns.length || !view?.turns.length))
              ? current : fixed;
            if (!view) return deny(404, 'NotFound');
            if (action === 'Latest') {
              const selection = view.launchFiles.map(({ fileId, versionId }) => ({ fileId, versionId }));
              if (!selection.some(item => item.fileId === body.fileId)) return deny(404, 'NotFound');
              await access.check(selection);
              const resolved = await reader.current({ userToken: token, selection }, body.fileId);
              if (!resolved) return deny(404, 'NotFound');
              return await store.latest(actor, id, body.requestId, resolved.value) ?? deny(409, 'Conflict');
            }
            if (action === 'Read') {
              if (!answers && view.turns.length) return deny(403, 'Operation');
              if (answers) {
                const allowed = [];
                await access.check(view.launchFiles.map(({ fileId, versionId }) => ({ fileId, versionId })));
                if (await permit('Events') === actor && await permit('RunRead') === actor) {
                  if (await permit('Ask') === actor && (tasks && view.launchFiles.every(item => isTextSource(item, answers)) ||
                      await access.ready(answers, view.launchFiles).catch(() => false)))
                    allowed.push('FileQa.Ask');
                  if (await permit('Regenerate') === actor) allowed.push('FileQa.Regenerate');
                  if (await permit('Reanalyze') === actor) allowed.push('FileQa.Reanalyze');
                }
                if (tasks && await permit('Latest') === actor) allowed.push('FileQa.Latest');
                if (await permit('Search').catch(() => null) === actor) allowed.push('FileQa.Search');
                if (tasks && await permit('Tasks') === actor) {
                  allowed.push('FileQa.Tasks');
                  if (await permit('Ack') === actor) allowed.push('FileQa.Ack');
                }
                if (tasks && await permit('Steer').catch(() => null) === actor) allowed.push('FileQa.Steer');
                if (tasks && await permit('Cancel') === actor) allowed.push('FileQa.Cancel');
                if (await permit('Evidence') === actor) {
                  allowed.push('FileQa.Evidence');
                  if (await permit('Download').catch(() => null) === actor) allowed.push('FileQa.Download');
                  if (await permit('Preview').catch(() => null) === actor) allowed.push('FileQa.Preview');
                }
                reply.header('X-Nexus-Actions', allowed.join(','));
              }
              if (pendingRuns.length) delivered(view.turns.filter(turn =>
                turn.state === 'Completed' && pendingRuns.includes(turn.runId)).map(turn => turn.runId));
              await disclose(view.turns);
              return view;
            }
            if (!answers) return deny(403, 'Operation');
            const result = await submitFileQuestion(req.body, view, {
              check: access.check,
              ready: files => access.ready(answers, files),
              supported: () => view.launchFiles.every(item => isTextSource(item, answers)),
              wait: tasks && accept ? question => tasks.jobs.wait(store, actor, id, question, async taskId => {
                const task = await accept(taskId, token);
                if (!task || task.actor !== actor) throw new AccessDenied();
                return task;
              }) : undefined,
              original: run => store.run(actor, run),
              answer: (question, original) => store.answer(actor, id, question, async (run, reserve) =>
                access.answer(answers, run, question, reserve, await original?.())),
            });
            return result ? reply.code(202).send(result) : deny(409, 'Conflict');
          }
          if (!answers || !runId) return deny(403, 'Operation');
          const run = await store.run(actor, runId);
          if (!run) return deny(404, 'NotFound');
          const { snapshot, items } = run;
          const guarded = run.requireCurrent && action !== 'Cancel' && action !== 'Ack';
          await (guarded ? current : fixed).check(items);
          if (action === 'Ack') {
            if (!tasks) return deny(403, 'Operation');
            return await tasks.jobs.acknowledge(store, actor, runId) ? reply.code(204).send() : deny(404, 'NotFound');
          }
          if (action === 'Cancel' || action === 'Steer') {
            if (!tasks) return deny(403, 'Operation');
            const receipt = action === 'Steer'
              ? await tasks.jobs.steerAnswer(store, actor, runId, body.requestId, body.text)
              : await tasks.jobs.cancelAnswer(store, actor, runId, body.requestId);
            return receipt ? reply.code(202).send(receipt) : deny(409, 'Conflict');
          }
          if (action === 'RunRead') {
            if (guarded && snapshot.state === 'Completed') delivered([runId]);
            await disclose([snapshot]);
            return snapshot;
          }
          if (action === 'Evidence' || action === 'Preview' || action === 'Download') {
            if (action !== 'Evidence' && await permit('Evidence') !== actor) return deny(403, 'Operation');
            const selected = selectedEvidence(run, runId, evidenceId!, pdfTextRevision);
            if (!selected) return deny(404, 'NotFound');
            const { item, locator } = selected;
            const session = { userToken: token, selection: items };
            if (action === 'Download') {
              const result = await reader.download(session, item);
              if (!result) return deny(403, 'Operation');
              const { content, fileName } = result.value;
              const name = encodeURIComponent(fileName).replace(/['()*!]/g, ch => '%' + ch.charCodeAt(0).toString(16));
              return reply.type('application/octet-stream').header('Content-Disposition', "attachment; filename*=UTF-8''" + name)
                .send(content);
            }
            if (action === 'Preview') {
              if (locator.kind === 'page') {
                const result = await reader.page(session, item, locator.page);
                if (!result) return deny(403, 'Operation');
                return reply.header('X-Content-Type-Options', 'nosniff').type('image/png').send(result.value);
              }
              const result = await reader.lines(session, item, locator.first, locator.last);
              if (!result || result.value.lines.at(-1) !== selected.excerpt) return deny(403, 'Operation');
              return result.value;
            }
            const excerpt = locator.kind === 'lines' ? await disclose([{ runId, segments: [] }], evidenceId!) : undefined;
            return { evidenceId, ...excerpt && { excerpt }, source: item, locator };
          }
          const after = req.headers['last-event-id'] ?? '0';
          if (typeof after !== 'string' || !/^\d+$/.test(after) || Number(after) > Number(snapshot.sequence))
            return deny(400, 'Request');
          const waiting = snapshot.state === 'WaitingForTask';
          const waited = waiting || Number(snapshot.sequence) === snapshot.segments.length + 2;
          const frames = [
            ...waited ? [{ event: 'state', data: { state: 'WaitingForTask', stage: 'parse' } }] : [],
            ...snapshot.segments.map(segment => ({ event: 'answer', data: { state: 'Running', segment } })),
            ...waiting ? [] : [{ event: 'terminal', data: {
              state: snapshot.state, outputMessageId: snapshot.outputMessageId, reason: snapshot.reason,
            } }],
          ];
          const segments = frames.slice(Number(after)).flatMap(({ data }) => 'segment' in data ? [data.segment] : []);
          if (guarded && segments.length) delivered([runId]);
          await disclose([{ runId, segments }]);
          return reply.type('text/event-stream').send(frames.map(({ event, data }, index) =>
            'id: ' + (index + 1) + '\nevent: ' + event + '\ndata: ' + JSON.stringify(data) + '\n\n'
          ).slice(Number(after)).join(''));
        } catch (error) {
          if (error instanceof InvalidFileQuestion) return deny(400, 'Request');
          if (error instanceof SubjectDenied) return deny(401, 'Subject');
          if (error instanceof Recheck) return deny(409, 'Recheck');
          if (error instanceof HiddenVersion) return deny(404, 'NotFound');
          if (error instanceof AccessDenied) return deny(403, 'Operation');
          if (error instanceof Reanalyze) return deny(409, 'reanalyze');
          if (error instanceof NotReady) return deny(409, 'Conflict');
          return deny(503, 'Unavailable');
        }
      },
    });
    const base = '/api/ai/file-qa';
    const conversation = base + '/conversations/:conversationId';
    const run = base + '/runs/:runId';
    const evidence = run + '/evidence/:evidenceId';
    const read = (action: Action): Select => ({ id, runId, body }) => body === undefined && fileUuid(id ?? runId) && action;
    const citation = (action: Action): Select => input => input.evidenceId?.startsWith('ev_') &&
      fileUuid(input.evidenceId.slice(3)) && read(action)(input);
    const message: Select = ({ id, body }) => fileUuid(id) && (body?.intent === 'ask' ? 'Ask' :
      body?.intent === 'regenerate' ? 'Regenerate' : body?.intent === 'reanalyze' ? 'Reanalyze' : false);
    route('POST', conversation + '/messages', message, true);
    route('POST', conversation + '/latest', ({ body, id }) => fileUuid(id) && fileUuid(body?.requestId) &&
      fileUuid(body.fileId) && Object.keys(body).length === 2 && 'Latest');
    route('GET', run, read('RunRead'));
    route('GET', base + '/tasks', ({ body }) => body === undefined && 'Tasks');
    route('POST', base + '/tasks/:runId/ack', read('Ack'));
    route('POST', run + '/commands', ({ runId, body }) => {
      if (!fileUuid(runId) || !fileUuid(body?.requestId)) return false;
      if (body.action === 'cancel') return Object.keys(body).length === 2 && 'Cancel';
      return body.action === 'steer' && Object.keys(body).length === 3 && typeof body.text === 'string' &&
        !!body.text.trim() && body.text.length <= 8000 && !body.text.includes('\0') && 'Steer';
    });
    route('GET', run + '/events', read('Events'));
    route('GET', evidence, citation('Evidence'));
    route('GET', evidence + '/download', citation('Download'));
    route('GET', evidence + '/preview', citation('Preview'));
    route('POST', '/internal/ai/file-launches', ({ body }) => isFileLaunch(body) && 'Issue');
    route('POST', base + '/launches/redeem', ({ body }) => fileUuid(body?.launchId) && fileUuid(body.requestId) &&
      Object.keys(body).every(k => ['launchId','requestId','temporary'].includes(k)) &&
      (!('temporary' in body) || typeof body.temporary === 'boolean') && 'Redeem');
    route('GET', base + '/conversations', ({ body, query, q }) => body === undefined &&
      Object.keys(query).every(k => k === 'q') && typeof q === 'string' &&
      Array.from(q).length <= 128 && !q.includes('\0') && 'Search');
    route('GET', conversation, read('Read'));
    route('DELETE', conversation, read('Delete'));
  });
}
