import { isDeepStrictEqual } from 'node:util';
import type { FastifyInstance, FastifyRequest } from 'fastify';
import { AccessDenied, fileAccess, HiddenVersion, Recheck, isTextSource, NotReady, Reanalyze, type Answers } from './file-answer.js';
import { acceptsFileQuestion, deriveFileQuestion, fileUuid, isFileLaunch, type VerifiedClaim, type openFileJobs, type openFileLaunches } from '@nexus/assistant-core';
import { pdfTextRevision } from '@nexus/knowledge-core';
import { machineToken, onlineFileReader, taskSubmitter, type Version } from '@nexus/file-access';
import { assistantSession } from './session.js';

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

export function parse(raw: string) {
  const body = JSON.parse(raw);
  const count = (json: string) => json.match(/"(?:[^"\\]|\\.)*"\s*:/g)?.length;
  if (count(raw) !== count(JSON.stringify(body))) throw Error();
  return body;
}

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
    routes.addContentTypeParser('application/json', { parseAs: 'string', bodyLimit: 65536 }, (_, raw, done) => {
      try { done(null, parse(String(raw))); } catch { done(Error('Request')); }
    });
    routes.setErrorHandler((_, req, reply) => reply.code(400).send({ code: 'Request', correlationId: req.id }));
    const route = (url: string, routeAction: Action) => routes.route({
      method: routeAction === 'Delete' ? 'DELETE' : ['Search', 'Tasks', 'Read', 'RunRead', 'Events', 'Evidence', 'Preview', 'Download'].includes(routeAction) ? 'GET' : 'POST', url,
      exposeHeadRoute: false,
      async handler(req, reply) {
        reply.header('cache-control', 'no-store');
        const deny = (status: number, code: string) => reply.code(status).send({ code, correlationId: req.id });
        const token = /^Bearer ([^\s,]+)$/.exec(req.headers.authorization ?? '')?.[1];
        if (!token || !req.raw.socket || req.protocol !== 'https') return deny(401, 'Subject');
        const body = req.body as { fileId: string; launchId: string; requestId: string; temporary?: boolean; action?: string; text: string; intent?: string; parentMessageId?: string };
        const action = routeAction === 'Cancel' && body?.action === 'steer' ? 'Steer' :
          routeAction !== 'Ask' ? routeAction :
          body?.intent === 'regenerate' ? 'Regenerate' : body?.intent === 'reanalyze' ? 'Reanalyze' : 'Ask';
        const { conversationId: id, runId, evidenceId } = req.params as Record<string, string>;
        const expectedUrl = url.replace(':conversationId', id ?? '').replace(':runId', runId ?? '')
          .replace(':evidenceId', evidenceId ?? '');
        const { q = '' } = req.query as { q?: string };
        const path = action === 'Search' ? req.url.split('?')[0] : req.url;
        if (path !== expectedUrl || (action === 'Issue' ? !isFileLaunch(body) :
            action === 'Redeem' ? !fileUuid(body?.launchId) || !fileUuid(body.requestId) ||
              !Object.keys(body).every(k => ['launchId','requestId','temporary'].includes(k)) ||
              'temporary' in body && typeof body.temporary !== 'boolean' :
            action === 'Latest' ? !fileUuid(id) || !fileUuid(body?.requestId) || !fileUuid(body.fileId) ||
              Object.keys(body).length !== 2 :
            action === 'Search' ? req.body !== undefined || !Object.keys(req.query as object).every(k => k === 'q') ||
              typeof q !== 'string' || Array.from(q).length > 128 || q.includes('\0') :
            action === 'Tasks' ? req.body !== undefined :
            action === 'Steer' ? !fileUuid(runId) || !fileUuid(body.requestId) || Object.keys(body).length !== 3 ||
              typeof body.text !== 'string' || !body.text.trim() || body.text.length > 8000 || body.text.includes('\0') :
            action === 'Cancel' ? !fileUuid(runId) || !fileUuid(body?.requestId) || Object.keys(body).length !== 2 ||
              body.action !== 'cancel' :
            routeAction === 'Ask' ? !fileUuid(id) || body?.intent !== action.toLowerCase() :
            req.body !== undefined || !fileUuid(id ?? runId) ||
              (action === 'Evidence' || action === 'Preview' || action === 'Download') && (!evidenceId?.startsWith('ev_') || !fileUuid(evidenceId.slice(3)))))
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
            const limits = answers?.excerpts;
            if (!limits) return;
            const deliveries = turns.map(turn => ({ runId: turn.runId,
              evidenceIds: citation ? [citation] : turn.segments.flatMap(segment => segment.kind === 'fact' ? segment.evidenceIds : []),
            })).filter(turn => turn.evidenceIds.length);
            if (!deliveries.length || action !== 'Evidence' && await permit('Evidence') !== actor ||
                await permit('Meter') !== actor) return;
            const delivery = await store.excerpts(actor, deliveries, limits === true ? undefined : limits);
            if (!delivery.quotes.size) return;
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
            if (citation) return delivery.quotes.get(citation);
            for (const turn of turns) delivery.annotate(turn.segments);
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
            const access = latest && (routeAction === 'Ask' || action === 'Read' && (pendingRuns.length || !view?.turns.length))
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
            if (action === 'Regenerate' || action === 'Reanalyze') {
              const question = deriveFileQuestion(req.body, view);
              if (!question) return deny(400, 'Request');
              await access.check(question.scope.files);
              const result = await store.answer(actor, id, question, async run => {
                if (question.intent === 'reanalyze') return access.answer(answers, run, question);
                const prior = await store.run(actor, question.derivedFrom);
                if (!prior || prior.snapshot.runId !== question.derivedFrom || prior.snapshot.state !== 'Completed' ||
                    prior.snapshot.outputMessageId !== body.parentMessageId ||
                    !isDeepStrictEqual(prior.items, question.scope.files)) throw new Reanalyze();
                return access.regenerate(answers, run, question, {
                  runId: question.derivedFrom, segments: prior.snapshot.segments, sources: prior.sources,
                });
              });
              return result ? reply.code(202).send(result) : deny(409, 'Conflict');
            }
            const question = req.body;
            if (!acceptsFileQuestion(question, view)) return deny(400, 'Request');
            await access.check(question.scope.files);
            if (tasks && accept && !await access.ready(answers, question.scope.files)) {
              if (!view.launchFiles.every(item => isTextSource(item, answers))) return deny(409, 'Conflict');
              const pending = await tasks.jobs.wait(store, actor, id, question, async taskId => {
                const task = await accept(taskId, token);
                if (!task || task.actor !== actor) throw new AccessDenied();
                return task;
              });
              return pending ? reply.code(202).send(pending) : deny(409, 'Conflict');
            }
            const result = await store.answer(actor, id, question, run => access.answer(answers, run, question));
            return result ? reply.code(202).send(result) : deny(409, 'Conflict');
          }
          if (!answers || !runId) return deny(403, 'Operation');
          const run = await store.run(actor, runId);
          if (!run) return deny(404, 'NotFound');
          const { snapshot, sources, items } = run;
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
            const entry = sources.find(([key, source]) => key === evidenceId && source.runId === runId)?.[1];
            if (!entry || !('fileId' in entry.source)) return deny(404, 'NotFound');
            const { fileId, versionId, line } = entry.source;
            if (!items.some(item => item.fileId === fileId && item.versionId === versionId)) return deny(404, 'NotFound');
            if (action === 'Download') {
              if (snapshot.state !== 'Completed' || !snapshot.segments.some(segment =>
                segment.kind === 'fact' && segment.evidenceIds.includes(evidenceId!))) return deny(404, 'NotFound');
              const result = await reader.download({ userToken: token, selection: items }, { fileId, versionId });
              if (!result) return deny(403, 'Operation');
              const { content, fileName } = result.value;
              const name = encodeURIComponent(fileName).replace(/['()*!]/g, ch => '%' + ch.charCodeAt(0).toString(16));
              return reply.type('application/octet-stream').header('Content-Disposition', "attachment; filename*=UTF-8''" + name)
                .send(content);
            }
            if (entry.source.parser === pdfTextRevision) {
              const location = entry.source.locator;
              if (location?.kind !== 'page' || location.method !== 'text' || location.parseId !== entry.source.parseId ||
                  location.line !== line || entry.source.blockId !== 'p' + location.page + '-' + line ||
                  !Number.isSafeInteger(location.page) || location.page < 1 || location.page > 128)
                return deny(404, 'NotFound');
              const { page, rect } = location;
              if (action === 'Preview') {
                const result = await reader.page({ userToken: token, selection: items }, { fileId, versionId }, page);
                if (!result) return deny(403, 'Operation');
                return reply.header('X-Content-Type-Options', 'nosniff').type('image/png').send(result.value);
              }
              const region = location.precision === 'region' && Array.isArray(rect) && rect.length === 4 &&
                rect.every(n => Number.isFinite(n) && n >= 0 && n <= 1) && rect[0] < rect[2] && rect[1] < rect[3];
              return { evidenceId, source: { fileId, versionId }, locator: { kind: 'page', page,
                ...region ? { precision: 'region', rect } : { precision: 'page' } } };
            }
            const first = entry.source.first ?? line;
            if (action === 'Preview') {
              if (entry.source.parser !== 'text-lines-v1' && entry.source.parser !== 'markdown-lines-v1')
                return deny(404, 'NotFound');
              const result = await reader.lines({ userToken: token, selection: items }, { fileId, versionId }, first, line);
              if (!result || result.value.lines.at(-1) !== entry.source.excerpt) return deny(403, 'Operation');
              return result.value;
            }
            const excerpt = await disclose([{ runId, segments: [] }], evidenceId!);
            return { evidenceId, ...excerpt && { excerpt }, source: { fileId, versionId }, locator: { kind: 'lines', first, last: line } };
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
          if (error instanceof Recheck) return deny(409, 'Recheck');
          if (error instanceof HiddenVersion) return deny(404, 'NotFound');
          if (error instanceof AccessDenied) return deny(403, 'Operation');
          if (error instanceof Reanalyze) return deny(409, 'reanalyze');
          if (error instanceof NotReady) return deny(409, 'Conflict');
          return deny(503, 'Unavailable');
        }
      },
    });
    route('/api/ai/file-qa/conversations/:conversationId/latest', 'Latest');
    route('/api/ai/file-qa/conversations/:conversationId/messages', 'Ask');
    route('/api/ai/file-qa/runs/:runId', 'RunRead');
    route('/api/ai/file-qa/tasks', 'Tasks');
    route('/api/ai/file-qa/tasks/:runId/ack', 'Ack');
    route('/api/ai/file-qa/runs/:runId/commands', 'Cancel');
    route('/api/ai/file-qa/runs/:runId/events', 'Events');
    route('/api/ai/file-qa/runs/:runId/evidence/:evidenceId', 'Evidence');
    route('/api/ai/file-qa/runs/:runId/evidence/:evidenceId/download', 'Download');
    route('/api/ai/file-qa/runs/:runId/evidence/:evidenceId/preview', 'Preview');
    route('/internal/ai/file-launches', 'Issue');
    route('/api/ai/file-qa/launches/redeem', 'Redeem');
    route('/api/ai/file-qa/conversations', 'Search');
    route('/api/ai/file-qa/conversations/:conversationId', 'Read');
    route('/api/ai/file-qa/conversations/:conversationId', 'Delete');
  });
}
