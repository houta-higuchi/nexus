import assert from 'node:assert/strict';
import test from 'node:test';
import { createAssistantApp, iamSession } from '@nexus/ai-api';

const application = 'Assistant';
const operation = 'Personal.List';
const options = {
  application, issuer: 'https://issuer.test/', authority: 'https://iam.test/',
  credential: 'service'.repeat(8), revision: 'r1',
  routes: { 'GET /api/ai/assistants': { operation, permission: 'Assistant.Personal' } },
};
const success = {
  schemaVersion: '1.0', stage: 'service', revision: 'r1', api: operation, operation,
  decisionId: 'decision', snapshot: 'snapshot', plans: [],
};

test('直调按实际 HTTP 入口复核，拒绝未登记路径及伪造操作，服务决策不能重用', async t => {
  let calls = 0;
  const session = iamSession(options, async (url, init) => {
    assert.equal(init.redirect, 'error');
    if (String(url) === 'https://issuer.test/auth/session?application=Assistant') {
      assert.equal(init.headers.authorization, 'Bearer proof');
      return Response.json({ sub: 'alice', permissions: ['Assistant.Access'] });
    }
    assert.equal(String(url), 'https://iam.test/authorization/v1/decisions');
    assert.equal(init.headers.authorization, 'Bearer ' + options.credential);
    assert.equal(init.headers['x-nexus-subject-proof'], 'proof');
    assert.deepEqual(JSON.parse(init.body), {
      schemaVersion: '1.0', application, mode: 'user', capabilities: [],
      stage: 'service', revision: 'r1', api: operation, operation,
    });
    calls++;
    if (calls === 1) return Response.json(success);
    if (calls === 2) return Response.json({ code: 'Operation' }, { status: 403 });
    return Response.json({ ...success, sourceDevice: 'sensor' });
  });
  const app = await createAssistantApp({ session });
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const base = await app.getUrl();
  const get = (path = 'assistants', extra = {}) => fetch(base + '/api/ai/' + path, {
    headers: { authorization: 'Bearer proof', ...extra },
  });
  assert.equal((await get('tasks')).status, 403);
  assert.equal((await get('assistants', { 'x-nexus-operation': 'other' })).status, 403);
  assert.equal((await get()).status, 200);
  assert.equal((await get()).status, 403);
  assert.equal((await get()).status, 503);
  assert.equal(calls, 3);
});

test('不接受阶段、版本、操作或计划与当前请求不一致的授权响应', async () => {
  for (const patch of [
    { stage: 'gateway' }, { revision: 'r2' }, { schemaVersion: '2.0' },
    { api: 'Other' }, { operation: 'Other' }, { decisionId: '' }, { snapshot: {} },
    { plans: null }, { plans: [{}] }, { previews: [] },
    { organization: 'org' }, { sourceDevice: 'sensor' }, { unexpected: true },
  ]) {
    const session = iamSession(options, async url => Response.json(String(url).includes('auth/session') ?
      { sub: 'alice', permissions: ['Assistant.Access'] } : { ...success, ...patch }));
    await assert.rejects(session('proof', { method: 'GET', path: '/api/ai/assistants' }));
  }
});

test('助手 HTTPS 入口的服务操作与发布清单一一对应', async () => {
  const { readFile } = await import('node:fs/promises');
  const { personalSession } = await import('@nexus/ai-api');
  const manifest = JSON.parse(await readFile(new URL('../../../../docs/ai/assistant/Assistant.json', import.meta.url)));
  let received;
  const session = personalSession({ ...options, routes: {} }, async (url, init) => {
    if (String(url).includes('auth/session')) return Response.json({ sub: 'alice', permissions: ['Assistant.Access'] });
    received = JSON.parse(init.body);
    return Response.json({ ...success, api: received.api, operation: received.operation });
  });
  for (const api of manifest.apis) {
    const [{ method, path }] = api.routes;
    const body = api.code === 'Personal.Ask' ?
      { requestId: 'q1', intent: 'ask', text: '准备会议', scope: { mode: 'auto' } } :
      { requestId: 'c1', assistantId: 'general' };
    const principal = await session('proof', { method, path: path.replace('{id}', ':id'), body });
    assert.equal(api.enabled, true);
    assert.equal(received.api, api.code);
    assert.equal(received.operation, api.operation);
    assert.deepEqual(principal.permissions, ['Assistant.Access', api.requiredFeatures]);
  }
  await assert.rejects(session('proof', { method: 'GET', path: '/api/ai/tasks' }), { status: 403 });
});

test('仅验证会话不能当作受控 API 的授权器，配置不完整或来源非 HTTPS 时保持关闭', async () => {
  const { assistantSession } = await import('@nexus/ai-api');
  const session = assistantSession(options.issuer, async () => Response.json({
    sub: 'alice', permissions: ['Assistant.Access'],
  }));
  await assert.rejects(session('proof', { method: 'GET', path: '/api/ai/assistants' }), { status: 403 });
  for (const patch of [
    { application: 'IAM' }, { authority: 'http://iam.test/' }, { authority: 'https://iam.test/path' },
    { credential: '' }, { revision: '' },
  ]) assert.throws(() => iamSession({ ...options, ...patch }));
});

test('个人登录只准普通提问，拒绝编辑、派生、技能和资料且不增加 Run', async t => {
  const { personalSession } = await import('@nexus/ai-api');
  const session = personalSession(options, async (url, init) => {
    if (String(url).includes('auth/session')) return Response.json({ sub: 'alice', permissions: ['Assistant.Access'] });
    const { api, operation } = JSON.parse(init.body);
    return Response.json({ ...success, api, operation });
  });
  const app = await createAssistantApp({ session });
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const base = await app.getUrl() + '/api/ai/conversations';
  const api = (path, body) => fetch(base + path, {
    method: body ? 'POST' : 'GET',
    headers: { authorization: 'Bearer proof', ...body && { 'content-type': 'application/json' } },
    body: JSON.stringify(body),
  });
  const create = { requestId: 'c1', assistantId: 'general' };
  assert.equal((await api('', { ...create, launchId: 'demo' })).status, 403);
  const { conversationId } = await (await api('', create)).json();
  const path = '/' + conversationId;
  const ask = { requestId: 'q1', intent: 'ask', text: '准备会议', scope: { mode: 'auto' } };
  for (const patch of [
    { scope: { mode: 'selectedOnly', files: [{ fileId: 'A', versionId: 'v1' }] } },
    { scope: { mode: 'knowledgeBases', knowledgeBaseIds: ['manual'] } },
    { scope: { mode: 'auto', files: [] } }, { skill: 'write' }, { editMessageId: 'm1' },
    { intent: 'regenerate' }, { intent: 'reanalyze' }, { extra: true },
  ]) assert.equal((await api(path + '/messages', { ...ask, ...patch })).status, 403);
  assert.deepEqual((await (await api(path)).json()).turns, []);
  assert.equal((await api(path + '/messages', ask)).status, 202);
});

test('IAM 会话、决策和拒绝响应按字节限制，超限立即停止分块读取', async () => {
  const profile = { sub: 'alice', permissions: ['Assistant.Access'] };
  for (const endpoint of ['session', 'decision', 'denial']) {
    let cancelled = false;
    const session = iamSession(options, async url => {
      const login = String(url).includes('auth/session');
      if (login !== (endpoint === 'session')) return Response.json(login ? profile : success);
      const data = login ? profile : endpoint === 'decision' ? success : { code: 'Subject' };
      const chunks = [JSON.stringify(data), ' '.repeat(32768), ' '.repeat(32768), ' '];
      const body = new ReadableStream({
        pull(controller) {
          if (chunks.length) controller.enqueue(Buffer.from(chunks.shift()));
          else controller.close();
        },
        cancel() { cancelled = true; },
      });
      return new Response(body, { status: endpoint === 'denial' ? 401 : 200 });
    });
    await assert.rejects(session('proof', { method: 'GET', path: '/api/ai/assistants' }));
    assert.equal(cancelled, true);
  }
});
