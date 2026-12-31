import assert from 'node:assert/strict';
import test from 'node:test';
import { createAssistantApp } from '@nexus/ai-api';

async function fixture(t, send) {
  const app = await createAssistantApp({
    session: async token => ['alice', 'bob', 'guest'].includes(token)
      ? { sub: token, permissions: token === 'guest' ? [] : ['Assistant.Access'] }
      : null,
    send,
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl();
  return (path, data, token = 'alice', extra) => fetch(url + '/api/ai/' + path, {
    method: data ? 'POST' : 'GET',
    headers: { authorization: 'Bearer ' + token, ...data && { 'content-type': 'application/json' }, ...extra },
    body: JSON.stringify(data),
  });
}

const start = { requestId: 'c1', assistantId: 'general' };

test('登录与应用准入后创建个人会话，不能注入所有者或跨主体读取', async t => {
  const api = await fixture(t);
  assert.equal((await api('assistants', undefined, 'fake')).status, 401);
  assert.equal((await api('assistants', undefined, 'guest')).status, 403);
  assert.equal((await api('conversations', { ...start, sub: 'bob' })).status, 400);
  assert.equal((await api('conversations', { ...start, assistantId: 'admin' })).status, 403);
  const response = await api('conversations', start);
  assert.equal(response.status, 201);
  const { conversationId } = await response.json();
  const path = 'conversations/' + conversationId;
  const view = await (await api(path)).json();
  assert.equal(view.assistantId, 'general');
  assert.equal(view.temporary, false);
  assert.equal((await api(path, undefined, 'bob')).status, 404);
});

const ask = { requestId: 'q1', intent: 'ask', scope: { mode: 'auto' }, text: '准备会议', model: 'fast' };

test('双标签重试共享一次 Pi 调用，冲突请求、跨用户快照和订阅均拒绝', async t => {
  const attempts = [];
  const gate = Promise.withResolvers();
  const api = await fixture(t, async request => {
    attempts.push(request);
    await gate.promise;
    return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
  });
  t.after(() => gate.resolve());
  const { conversationId } = await (await api('conversations', start)).json();
  const path = 'conversations/' + conversationId + '/messages';
  const [first, second] = await Promise.all([api(path, ask), api(path, { model: 'fast', ...ask })]);
  assert.equal(first.status, 202);
  const ref = await first.json();
  assert.ok(ref.runId && ref.inputMessageId);
  assert.deepEqual(await second.json(), ref);
  assert.equal((await api(path, { ...ask, text: '另一问' })).status, 409);
  assert.equal((await api(path, { ...ask, requestId: 'new' })).status, 409);
  const run = 'runs/' + ref.runId;
  assert.equal((await api(run, undefined, 'bob')).status, 404);
  assert.equal((await api(run + '/events', undefined, 'bob')).status, 404);
  const events = await api(run + '/events');
  gate.resolve();
  const stream = await events.text();
  assert.match(stream, /event: answer[\s\S]*event: answer[\s\S]*event: terminal/);
  const result = await (await api(run)).json();
  assert.equal(result.state, 'Completed');
  assert.equal(result.segments.map(s => s.text).join(''), '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。');
  assert.equal((await api(run + '/events', undefined, 'alice', { 'Last-Event-ID': result.sequence })).status, 200);
  assert.deepEqual(await (await api(path, ask)).json(), ref);
  assert.equal(attempts.length, 1);
  assert.equal(attempts[0].model, 'sample-fast');
});

test('按助手核验模式与具体模型，普通追问保留历史，临时会话没有跨会话记忆', async t => {
  const attempts = [];
  const api = await fixture(t, async request => {
    attempts.push(request);
    return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
  });
  const conversation = async data => 'conversations/' + (await (await api('conversations', data)).json()).conversationId;
  const temp = await conversation({ ...start, temporary: true });
  for (const model of ['deep', { model: 'sample-pro' }]) {
    assert.equal((await api(temp + '/messages', { ...ask, model })).status, 403);
  }
  assert.equal(attempts.length, 0);
  const normal = await conversation({ requestId: 'writer', assistantId: 'writer' });
  async function question(path, data) {
    const response = await api(path + '/messages', data);
    assert.equal(response.status, 202);
    const { runId } = await response.json();
    await (await api('runs/' + runId + '/events')).text();
    const snapshot = await (await api('runs/' + runId)).json();
    assert.equal(snapshot.state, 'Completed');
    return snapshot.outputMessageId;
  }
  const parentMessageId = await question(normal, { ...ask, text: '普通会话独有', model: { model: 'sample-pro' } });
  await question(temp, { ...ask, text: '临时会话独有' });
  await question(normal, { ...ask, model: 'deep', parentMessageId, requestId: 'q2' });
  assert.deepEqual(attempts.map(req => req.model), ['sample-pro', 'sample-fast', 'sample-pro']);
  assert.match(attempts[2].parts[0].content, /写作/);
  assert.match(JSON.stringify(attempts[2]), /普通会话独有/);
  assert.doesNotMatch(JSON.stringify(attempts[1]), /普通会话独有|memory/);
  assert.doesNotMatch(JSON.stringify(attempts[2]), /临时会话独有|memory/);
  const view = await (await api(normal)).json();
  assert.equal(view.turns.length, 2);
  assert.equal(view.turns[1].parentMessageId, parentMessageId);
  assert.equal((await (await api(temp)).json()).temporary, true);
});

test('会话验证面向固定 HTTPS 颁发者，禁用重定向，拒绝过期令牌与授权依赖故障', async () => {
  const { assistantSession } = await import('@nexus/ai-api');
  assert.throws(() => assistantSession('http://untrusted.test'));
  const verify = assistantSession('https://sso.test/', async (url, init) => {
    assert.equal(String(url), 'https://sso.test/auth/session?application=Assistant');
    assert.equal(init.redirect, 'error');
    assert.ok(init.signal);
    const token = init.headers.authorization;
    if (token === 'Bearer alice') return Response.json({ sub: 'user-1', permissions: ['Assistant.Access'] });
    if (token === 'Bearer stale') return new Response(null, { status: 401 });
    if (token === 'Bearer revoked') return new Response(null, { status: 403 });
    return new Response(null, { status: 503 });
  });
  assert.equal((await verify('alice')).sub, 'user-1');
  assert.equal(await verify('stale'), null);
  await assert.rejects(verify('revoked'), { status: 403 });
  await assert.rejects(verify('unavailable'));
});
