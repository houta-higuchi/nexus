import test from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID as uuid } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { openAttachments, createAttachmentApp, attachmentAnswerWorker, purgeAttachments } from '@nexus/ai-api';

const database = process.env.PRIVATE_ATTACHMENT_DB;
const { apis } = JSON.parse(readFileSync(new URL('../../../../docs/ai/assistant/attachment.json', import.meta.url)));
const config = { authority: 'https://iam', issuer: 'https://issuer', file: 'https://file', sourceRevision: '1', targetRevision: '2' };
const online = { clientId: 'online', credential: 'o'.repeat(32), secret: 'test' };
const issue = { clientId: 'worker', credential: 'i'.repeat(32), secret: 'test' };

test('私有站点和任务只向本人交付同版结果和引用，下载与回放在交付前再核权', { skip: !database }, async t => {
  let now = Date.now(), interrupted = true;
  const actor = uuid(), other = uuid(), roleId = uuid(), store = openAttachments(database, () => now);
  await store.migrate();
  const excerpt = 'E001 上限为 75℃。', bytes = Buffer.from('测试\n' + excerpt);
  const file = { fileId: uuid(), versionId: uuid(), fileName: 'file.txt', version: 1, expiresAt: Date.now() + 86400000 };
  const blocked = new Set();
  const audit = [], decisionId = uuid().replaceAll('-', '');
  let lastCall;
  let download = 'ok', calls = 0, rankings = 0;

  const send = async req => {
    const url = new URL(req.url);
    if (url.origin === config.issuer) return Response.json({ token_type: 'Bearer', access_token: 'machine' });
    if (url.origin === config.file) {
      lastCall = req.headers.get('x-nexus-call-id');
      if (url.pathname.endsWith('/check')) return new Response(null, { status: 204 });
      if (url.pathname.endsWith('/lines')) return Response.json({ lines: [excerpt] });
      if (url.pathname.endsWith('/content') && interrupted) {
        interrupted = false;
        throw Error('读取中断');
      }
      if (url.pathname.endsWith('/content')) return new Response(bytes, { headers: { 'content-type': 'application/octet-stream' } });
      if (url.pathname.endsWith('/download')) {
        if (download === 'revoke') blocked.add('Attachment.Download');
        return new Response(download === 'wrong' ? Buffer.from('wrong') : bytes, { headers: { 'content-type': 'application/octet-stream', 'content-disposition': "attachment; filename*=UTF-8''file.txt" } });
      }
      return Response.json(file);
    }
    const { stage, mode, entry, call, target, api, operation, revision, taskId } = await req.json();
    if (call) {
      if (call.taskId) {
        assert.equal(await store.verify(call.taskId, { actorId: actor, clientId: 'worker', target, call }), true);
      }
      return Response.json({ callId: call.callId, chainId: 'chain', expiresAt: new Date(Date.now() + 30000).toISOString() },
        { headers: { 'x-nexus-delegation-proof': 'delegated' } });
    }
    const common = { schemaVersion: '1.0', decisionId, snapshot: 's', stage };
    if (api) return Response.json({ ...common, api, operation, revision, plans: [] }, {
      headers: {
        'x-nexus-task-id': req.headers.get('x-nexus-task-id'), 'x-nexus-task-actor': actor,
        ...stage === 'service' && { 'x-nexus-task-proof': 'relation' }
      }
    });
    if (blocked.has(entry.api)) return Response.json({ code: 'Operation', correlationId: 'c' }, { status: 403 });
    const { resource, action, purpose, fieldCeiling: fields } = apis.find(x => x.code === entry.api).uses[0];
    const subjectId = req.headers.get('x-nexus-subject-proof') === 'other' ? other : actor;
    return Response.json({
      ...common, entry, mode, taskId, subject: {
        kind: 'user', subjectId, assignments: [{
          roleId, source: 'global',
          sourceId: 'source', organizationId: null, feature: entry.api, resource, action, purpose, fields, boundary: 'self', mandatory: { type: 'all' }
        }]
      }
    });
  };
  const app = await createAttachmentApp({ audit: event => audit.push(event), store, config, online, site: 's'.repeat(32), submit: 'a'.repeat(32), https: {} }, send);
  t.after(async () => { await app.close(); await store.close(); });
  const api = app.getHttpAdapter().getInstance();
  api.addHook("onRequest", async req => { req.raw.socket.encrypted = true; });
  await app.init();
  const invoke = (path, payload, who = 'actor') => api.inject({
    method: payload ? 'POST' : 'GET', url: '/api/ai/private-attachments' + path,
    headers: { authorization: 'Bearer ' + who, ...payload && { 'content-type': 'application/json', 'x-nexus-csrf': '1' } }, payload
  });
  const upload = { requestId: uuid(), fileName: file.fileName, content: bytes.toString('base64') };
  assert.equal((await invoke('', { ...upload, owner: actor })).statusCode, 400);
  assert.equal((await invoke('', '{"requestId":"a","requestId":"b"}')).statusCode, 400);
  const reply = await invoke('', upload);
  assert.equal(reply.statusCode, 200, reply.body);
  assert.deepEqual(audit.at(-1), {
    correlationId: audit.at(-1)?.correlationId, actorId: actor, operation: 'Attachment.Upload',
    decisionId, callId: lastCall, versionId: file.versionId, status: 200, result: 'complete',
  });
  const chat = '/conversations/' + reply.json().conversationId;
  const denied = await invoke(chat, undefined, 'other');
  assert.equal(denied.statusCode, 404);
  assert.deepEqual(audit.at(-1), {
    correlationId: denied.json().correlationId, actorId: other, operation: 'Attachment.History',
    decisionId, status: 404, result: 'denied',
  });
  assert.equal((await invoke(chat + '/reuse', { requestId: uuid() }, 'other')).statusCode, 404);
  assert.equal((await invoke('', { ...upload, content: Buffer.from('其他').toString('base64') })).statusCode, 409);
  assert.equal((await invoke(chat)).headers['x-nexus-actions'], 'Reuse,Ask,Result,Cancel,Replay,Preview,Download');
  const run = '/runs/' + (await invoke(chat + '/messages', { requestId: uuid(), text: 'E001 上限' })).json().runId;
  const model = {
    revision: 'isolated', purpose: 'inference', selection: 'auto', notify() { }, authorized: () => true,
    deployments: [{ id: 'isolated', zone: 'dedicated', provider: 'local', model: 'fixture', levels: ['Restricted'], capabilities: ['text'], maxInputBytes: 65536 }],
    routes: [{ purpose: 'inference', selection: 'auto', deployments: ['isolated'] }],
    async send(req) {
      calls++; const doc = JSON.parse(req.parts[1].content);
      return JSON.stringify([{ kind: 'fact', text: doc.excerpt, evidenceIds: [doc.evidenceId] }]);
    }
  };
  const rerank = {
    ...model, purpose: 'rerank', deployments: [{ ...model.deployments[0], capabilities: ['rerank'] }],
    routes: [{ purpose: 'rerank', selection: 'auto', deployments: ['isolated'] }], async send() { rankings++; return [0]; }
  };
  const worker = attachmentAnswerWorker({ store, config, worker: 'w'.repeat(32), data: 'd'.repeat(32), issue, model, rerank }, send);
  const message = { taskId: run.slice(6) };
  assert.equal(await worker.wake(message), false);
  assert.equal((await invoke(run)).json().status, 'waiting');
  assert.deepEqual((await worker.pending()).find(m => m.taskId === message.taskId), message);
  assert.equal(await worker.wake(message), true);
  assert.equal(await worker.wake(message), false);
  const result = (await invoke(run)).json();
  assert.match(result.answer, /75℃/);
  const source = run + '/evidence/' + result.evidence[0].evidenceId;
  assert.deepEqual((await invoke(source + '/preview')).json(), { lines: [excerpt] });
  assert.deepEqual((await invoke(source + '/download')).rawPayload, bytes);
  assert.equal((await invoke(source + '/download', undefined, 'other')).statusCode, 404);
  download = 'wrong';
  assert.equal((await invoke(source + '/download')).statusCode, 503);
  assert.equal(audit.at(-1).result, 'failed');
  assert.doesNotMatch(JSON.stringify(audit), /E001|75℃|file.txt|Bearer|delegated|"relation"/);
  download = 'revoke';
  assert.equal((await invoke(source + '/download')).statusCode, 403);
  for (const use of ['Attachment.Rerank', 'Attachment.Model']) {
    const taskId = (await invoke(chat + '/messages', { requestId: uuid(), text: 'E001 上限' })).json().runId;
    blocked.add(use);
    assert.equal(await worker.wake({ taskId }), false);
    assert.equal((await invoke('/runs/' + taskId)).json().status, 'failed');
    blocked.delete(use);
  }
  assert.equal(calls, 1);
  assert.equal(rankings, 2);
  for (const provider of [rerank, model]) {
    const taskId = (await invoke(chat + '/messages', { requestId: uuid(), text: 'E001 上限' })).json().runId;
    const abort = new AbortController();
    const previous = provider.send;
    let cancelled = false;
    provider.send = async (_, signal) => {
      abort.abort();
      cancelled = signal.aborted;
      throw Error('取消');
    };
    assert.equal(await worker.wake({ taskId }, abort.signal), false);
    assert.ok(cancelled);
    provider.send = previous;
    if (provider === model) assert.equal(await worker.wake({ taskId }), false);
  }
  const cancelled = (await invoke(chat + '/messages', { requestId: uuid(), text: 'E001 上限' })).json().runId;
  let observed = false;
  model.send = async (_, signal) => {
    await invoke('/runs/' + cancelled + '/cancel', { requestId: uuid() });
    await new Promise(resolve => {
      const timer = setTimeout(resolve, 5000);
      if (signal.aborted) { clearTimeout(timer); resolve(); }
      else signal.addEventListener('abort', () => { clearTimeout(timer); resolve(); }, { once: true });
    });
    observed = signal.aborted;
    throw Error('取消');
  };
  assert.equal(await worker.wake({ taskId: cancelled }), false);
  assert.ok(observed);
  assert.equal((await invoke('/runs/' + cancelled)).json().status, 'cancelled');
  assert.match((await invoke(run + '/events')).body, /75℃/);
  blocked.add('Attachment.Result');
  assert.equal((await invoke(run + '/events')).statusCode, 403);
  blocked.clear();
  now = file.expiresAt;
  for (const path of [chat, run, run + '/events', source + '/preview', source + '/download']) {
    const hidden = await invoke(path);
    assert.equal(hidden.statusCode, 404);
    assert.doesNotMatch(hidden.body, /E001|75℃|file.txt/);
  }
  assert.ok(await store.purge() >= 1);
  now--;
  assert.equal((await invoke(run)).statusCode, 404);
});

test('清理必须独立准入，拒绝和任务号错配不删除，到期补扫可重试', { skip: !database }, async t => {
  let now = Date.now();
  const store = openAttachments(database, () => now);
  t.after(() => store.close());
  await store.migrate();
  const actor = uuid(), file = { fileId: uuid(), versionId: uuid(), version: 1, fileName: 'file.txt', expiresAt: now + 1 };
  const chat = await store.bind(actor, uuid(), file, Buffer.from('测试'));
  now++;
  let mode = 'deny';
  const send = async req => {
    if (req.url === config.issuer + '/connect/token') return Response.json({ token_type: 'Bearer', access_token: 'purge' });
    if (mode === 'deny') return new Response(null, { status: 403 });
    const { application, mode: identity, stage, api, operation, revision } = await req.json();
    assert.deepEqual([application, identity, stage, api, req.headers.get('x-nexus-subject-proof')],
      ['Assistant', 'machine', 'task', 'Attachment.Purge', 'purge']);
    return Response.json({ schemaVersion: '1.0', api, operation, revision, stage, decisionId: 'd', snapshot: 's', plans: [] },
      { headers: { 'x-nexus-task-id': mode === 'wrong' ? uuid() : req.headers.get('x-nexus-task-id'), 'x-nexus-task-actor': uuid() } });
  };
  const purge = () => purgeAttachments({ store, config, credential: 'p'.repeat(32), clientId: 'cleaner', secret: 'secret' }, send);
  await assert.rejects(purge());
  mode = 'wrong';
  await assert.rejects(purge());
  now--;
  assert.deepEqual(await store.selection(actor, chat), file);
  now++;
  mode = 'ok';
  assert.ok(await purge() >= 1);
  assert.equal(await purge(), 0);
});

test('任务回查拒绝额外实参、失效租约及附加身份', { skip: !database }, async t => {
  const { default: fastify } = await import('fastify');
  const { registerAttachmentVerification } = await import('@nexus/ai-api');
  const server = fastify({ trustProxy: true });
  let now = Date.now();
  const store = openAttachments(database, () => now);
  t.after(async () => { await server.close(); await store.close(); });
  await store.migrate();
  const actor = uuid(), fileId = uuid(), versionId = uuid(), roleId = uuid();
  const chat = await store.bind(actor, uuid(), {
    fileId, versionId, fileName: 't.txt', version: 1, expiresAt: now + 60000,
  }, Buffer.from('测试'));
  const taskId = await store.ask(actor, chat, uuid(), 'E001', async id => ({ actor, taskId: id, proof: uuid() }));
  const lease = await store.claim(taskId);
  const call = { taskId, callId: uuid(), purpose: 'qa', fileId, versionId };
  const api = 'FileAttachment.Content';
  const target = { application: 'File', revision: '2', api, operation: api };
  const clientId = 'verifier';
  const valid = { actorId: actor, clientId: 'work', call, target };
  const check = (payload, extra = {}) => server.inject({
    method: 'POST', url: '/internal/ai/private-attachment-tasks/' + taskId + '/verify', payload,
    headers: { authorization: 'Bearer service', 'x-forwarded-proto': 'https', ...extra },
  });
  registerAttachmentVerification(server, { store, config, credential: 'v'.repeat(32), clientId, roleId }, async req => {
    const { entry, mode, stage } = await req.json();
    return Response.json({ entry, mode, stage, schemaVersion: '1.0', decisionId: 'd', snapshot: 's',
      subject: { subjectId: uuid(), kind: 'service', clientId, assignments: [{
        roleId, sourceId: 'id', source: 'machine', feature: 'Attachment.VerifyTask', action: 'Read',
        resource: 'PrivateConversation', purpose: 'verifyTask', boundary: 'global', organizationId: null,
        mandatory: { type: 'all' }, fields: {},
      }] },
    });
  });
  await lease.register('Content', 'work', '2', call.callId);
  assert.equal((await check(valid)).statusCode, 204);
  assert.equal((await check(valid, { cookie: 'user' })).statusCode, 401);
  assert.equal((await check({ ...valid, call: { ...call, extra: true } })).statusCode, 400);
  assert.equal((await check({ ...valid, actorId: uuid() })).statusCode, 404);
  now += 60000;
  assert.equal((await check(valid)).statusCode, 404);
  await assert.rejects(lease.finish());
  assert.equal((await store.pending()).some(m => m.taskId === taskId), false);
});

test('私有附件站点缺少交付审计接收端时拒绝启动', async () => {
  await assert.rejects(createAttachmentApp({ config, online, site: 's'.repeat(32), submit: 'a'.repeat(32) }), /审计/);
});

test('附件站点同步审计失败后，其他入口同样拒绝服务', async t => {
  const events = [];
  const app = await createAttachmentApp({
    config, online, site: 's'.repeat(32), submit: 'a'.repeat(32),
    audit(event) {
      events.push(event);
      if (events.length === 1) throw Error('接收端写入失败');
    },
  });
  t.after(() => app.close());
  await app.init();
  const api = app.getHttpAdapter().getInstance();
  const url = '/api/ai/private-attachments';
  assert.equal((await api.inject({ method: 'POST', url })).statusCode, 401);
  assert.equal((await api.inject({ method: 'GET', url: url + '/runs/' + uuid() })).statusCode, 503);
  assert.deepEqual(events.map(e => [e.operation, e.result]), [
    ['Attachment.Upload', 'denied'], ['Attachment.Result', 'failed'],
  ]);
});
