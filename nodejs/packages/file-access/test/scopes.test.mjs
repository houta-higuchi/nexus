import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID, createHash } from 'node:crypto';
import * as access from '@nexus/file-access';

const config = { authority: 'https://iam', issuer: 'https://issuer', file: 'https://file',
  sourceRevision: '2', targetRevision: '3' };
const site = 's'.repeat(32);
const service = { credential: 'i'.repeat(32), clientId: 'private', secret: 'secret' };
const actor = randomUUID(), roleId = randomUUID();
const target = { fileId: randomUUID(), versionId: randomUUID() };
const read = { read: 'plain', permissions: [] };

test('本人附件仅接受与操作一致的完整分配，不拼接身份或字段', async () => {
  const api = 'Attachment.Result';
  const fields = { status: read, answer: read, evidence: read };
  const row = { roleId, sourceId: 'd-0', source: 'global', organizationId: null, feature: api,
    resource: 'PrivateConversation', action: 'Read', purpose: 'result', boundary: 'self', mandatory: { type: 'all' }, fields };
  let assignments = [row];
  const app = access.attachmentSite(config, site, service, async request => {
    assert.equal(request.url, 'https://iam/authorization/v1/private-attachments-decisions');
    assert.equal(request.headers.get('authorization'), 'Bearer ' + site);
    assert.equal(request.headers.get('x-nexus-subject-proof'), 'session');
    const entry = { application: 'Assistant', api, operation: api, revision: '2' };
    const expected = { schemaVersion: '1.0', stage: 'service', mode: 'user', entry };
    assert.deepEqual(await request.json(), { ...expected, capabilities: ['privateAttachmentAssignment'] });
    return Response.json({ ...expected, decisionId: 'd', snapshot: 'snapshot',
      subject: { kind: 'user', subjectId: actor, assignments } });
  });
  assert.equal(await app.authorize('session', api), actor);
  for (const bad of [{ boundary: 'global' }, { fields: { answer: read } }, { purpose: 'history' },
    { mandatory: { type: 'other' } }, { organizationId: randomUUID() }, { source: 'machine' }, {}]) {
    assignments = [row, { ...row, ...bad }];
    await assert.rejects(app.authorize('session', api), { status: 503 });
  }
});

import { readFileSync } from 'node:fs';
const { apis } = JSON.parse(readFileSync(new URL('../../../../docs/ai/assistant/attachment.json', import.meta.url)));
const job = { actor, taskId: randomUUID(), callId: randomUUID(), proof: 'task' };

test('逐项核对清单、代用户任务和专机回查，角色错配或跨用途拒绝', async () => {
  const send = async request => {
    const { entry, mode, stage, taskId } = await request.json();
    const machine = mode === 'machine';
    if (mode === 'onBehalfTask') {
      assert.equal(stage, 'task');
      assert.equal(taskId, job.taskId);
      assert.equal(request.headers.get('x-nexus-subject-proof'), job.proof);
    }
    const { resource, action, purpose, fieldCeiling } = apis.find(a => a.code === entry.api).uses[0];
    return Response.json({ schemaVersion: '1.0', decisionId: 'd', snapshot: 's', entry, mode, stage, taskId,
      subject: { subjectId: actor, kind: machine ? 'service' : 'user', clientId: machine ? 'verifier' : undefined,
        assignments: [{ roleId, source: machine ? 'machine' : 'global', sourceId: 'd', organizationId: null,
          feature: entry.api, resource, action, purpose, fields: fieldCeiling, boundary: machine ? 'global' : 'self',
          mandatory: { type: 'all' } }] } });
  };
  const online = access.attachmentSite(config, site, service, send);
  const worker = access.attachmentWorker(config, site, service, send);
  for (const { code, uses, enabled, entryKind } of apis) {
    assert.equal(enabled, false);
    if (!uses.length || code === 'Attachment.VerifyTask') continue;
    assert.equal(await online.authorize('session', code), actor);
    if (entryKind === 'internal') assert.equal(await worker.authorize(job, code), actor);
    else await assert.rejects(worker.authorize(job, code), { status: 403 });
  }
  await assert.rejects(worker.authorize({ ...job, actor: randomUUID() }, 'Attachment.Parse'), { status: 403 });
  await access.attachmentVerifier(config, site, 'verifier', roleId, send)('verify');
  await assert.rejects(access.attachmentVerifier(config, site, 'verifier', randomUUID(), send)('verify'), { status: 503 });
});

test('创建绑定实际摘要，线上检查、原行、原件和任务逐次换票，仅发送机器和短证明', async () => {
  const content = Buffer.from('第一行');
  const fileName = '合成.txt';
  const input = { requestId: randomUUID(), fileName, content: content.toString('base64') };
  const created = { ...target, version: 1, fileName, expiresAt: Date.now() + 86400000 };
  let issue, corrupt = false;
  const calls = [];
  const send = async request => {
    const url = new URL(request.url);
    if (url.origin === config.issuer) return Response.json({ token_type: 'Bearer', access_token: 'machine' });
    if (url.origin === config.authority) {
      issue = await request.json();
      const { call, mode } = issue;
      assert.equal(request.headers.get('authorization'), 'Bearer ' + service.credential);
      assert.equal(request.headers.get('x-nexus-upstream-proof'), mode === 'delegated' ? 'session' : job.proof);
      assert.equal(request.headers.get('x-nexus-subject-proof'), 'machine');
      return Response.json({ chainId: 'chain', callId: corrupt ? randomUUID() : call.callId,
        expiresAt: new Date(Date.now() + 10000) }, { headers: { 'x-nexus-delegation-proof': 'short' } });
    }
    const { call, source } = issue;
    calls.push(source.api);
    assert.equal(url.origin, config.file);
    assert.equal(request.headers.get('authorization'), 'Bearer machine');
    assert.equal(request.headers.get('x-nexus-upstream-proof'), 'short');
    assert.equal(request.headers.get('x-nexus-call-id'), call.callId);
    assert.equal(request.headers.get('x-nexus-task-id'), call.taskId ?? null);
    if (source.api === 'Attachment.Upload') {
      assert.deepEqual(await request.json(), input);
      assert.equal(call.sha256, createHash('sha256').update(content).digest('hex'));
      assert.equal(call.length, 9);
      return Response.json(created);
    }
    if (url.pathname.endsWith('/check')) {
      assert.equal(request.headers.get('x-nexus-purpose'), 'reuse');
      return new Response(null, { status: 204 });
    }
    if (url.pathname.endsWith('/lines')) {
      assert.deepEqual(await request.json(), { first: 1, last: 1 });
      return Response.json({ lines: ['第一行'] });
    }
    const headers = { 'content-type': 'application/octet-stream' };
    if (url.pathname.endsWith('/download')) headers['content-disposition'] = "attachment; filename*=UTF-8''" + encodeURIComponent(fileName);
    else assert.equal(call.callId, job.callId);
    return new Response(content, { headers });
  };
  const app = access.attachmentSite(config, site, service, send);
  assert.deepEqual(await app.create('session', input), created);
  await app.check('session', 'Attachment.Reuse', target);
  assert.deepEqual(await app.lines('session', target, 1, 1), ['第一行']);
  assert.deepEqual(await app.original('session', target), { fileName, content });
  assert.deepEqual(await access.attachmentWorker(config, site, service, send).content(job, target), content);
  corrupt = true;
  await assert.rejects(app.original('session', target), { status: 503 });
  await assert.rejects(app.create('session', { ...input, fileName: '../bad.txt' }), { status: 400 });
  assert.deepEqual(calls, ['Attachment.Upload', 'Attachment.Reuse', 'Attachment.Preview', 'Attachment.Download', 'Attachment.Run']);
});

test('私有上传的非 UTF-8、空文本和 NUL 在签发前按 400 拒绝', async () => {
  let sent = false;
  const app = access.attachmentSite(config, site, service, async () => {
    sent = true;
    throw Error();
  });
  for (const content of ['/w==', '77u/', 'YQBi']) {
    await assert.rejects(app.create('session', { requestId: randomUUID(), fileName: 'test.txt', content }), { status: 400 });
  }
  assert.equal(sent, false);
});
