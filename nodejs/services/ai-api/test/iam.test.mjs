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
    return ++calls === 1 ? Response.json(success) : Response.json({ code: 'Operation' }, { status: 403 });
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
  assert.equal(calls, 2);
});

test('不接受阶段、版本、操作或计划与当前请求不一致的授权响应', async () => {
  for (const patch of [
    { stage: 'gateway' }, { revision: 'r2' }, { schemaVersion: '2.0' },
    { api: 'Other' }, { operation: 'Other' }, { decisionId: '' }, { snapshot: {} },
    { plans: null }, { plans: [{}] }, { previews: [] },
  ]) {
    const session = iamSession(options, async url => Response.json(String(url).includes('auth/session') ?
      { sub: 'alice', permissions: ['Assistant.Access'] } : { ...success, ...patch }));
    await assert.rejects(session('proof', 'GET', '/api/ai/assistants'));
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
    const principal = await session('proof', method, path.replace('{id}', ':id'));
    assert.equal(api.enabled, true);
    assert.equal(received.api, api.code);
    assert.equal(received.operation, api.operation);
    assert.deepEqual(principal.permissions, ['Assistant.Access', api.requiredFeatures]);
  }
  await assert.rejects(session('proof', 'GET', '/api/ai/tasks'), { status: 403 });
});

test('仅验证会话不能当作受控 API 的授权器，配置不完整或来源非 HTTPS 时保持关闭', async () => {
  const { assistantSession } = await import('@nexus/ai-api');
  const session = assistantSession(options.issuer, async () => Response.json({
    sub: 'alice', permissions: ['Assistant.Access'],
  }));
  await assert.rejects(session('proof', 'GET', '/api/ai/assistants'), { status: 403 });
  for (const patch of [
    { application: 'IAM' }, { authority: 'http://iam.test/' }, { authority: 'https://iam.test/path' },
    { credential: '' }, { revision: '' },
  ]) assert.throws(() => iamSession({ ...options, ...patch }));
});
