import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import test from 'node:test';
import { createAssistantApp } from '@nexus/ai-api';

async function start(t, options = {}, owner = randomUUID()) {
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }), ...options,
  });
  await app.listen(0, '127.0.0.1');
  const url = await app.getUrl();
  t.after(() => app.close());
  const api = (path, body, user = owner) => fetch(url + '/api/ai/' + path, {
    method: body === null ? 'DELETE' : body ? 'POST' : 'GET',
    headers: { authorization: 'Bearer ' + user, ...body && { 'content-type': 'application/json' } },
    body: body ? JSON.stringify(body) : undefined,
  });
  async function list(q = '', archived = false, user) {
    const result = await api('conversations?' + new URLSearchParams({ q, archived }), undefined, user);
    assert.equal(result.status, 200);
    return result.json();
  }
  async function create(text, user, scope = { mode: 'auto' }) {
    const { conversationId } = await (await api('conversations', {
      requestId: randomUUID(), assistantId: 'general',
    }, user)).json();
    const path = 'conversations/' + conversationId;
    const { runId } = await (await api(path + '/messages', {
      text, scope, requestId: 'q', intent: 'ask',
    }, user)).json();
    await (await api('runs/' + runId + '/events', undefined, user)).text();
    return { path, runId, conversationId };
  }
  return { api, list, create, close: () => app.close() };
}

test('标题来自第一问，同词搜索只显示本人的片段并定位回答分支', async t => {
  const { api, list, create } = await start(t);
  const mine = await create('准备会议  甲');
  const other = await create('准备会议  乙', 'other');
  assert.deepEqual((await list()).map(row => row.title), ['准备会议 甲']);
  const [match] = await list('会议');
  assert.equal(match.conversationId, mine.conversationId);
  assert.match(match.snippet, /甲/);
  assert.deepEqual((await list('会议', false, 'other')).map(row => row.conversationId), [other.conversationId]);
  const [answer] = await list('负责人');
  assert.equal(answer.branch, mine.runId);
  assert.match(answer.snippet, /负责人/);
  assert.equal((await api(other.path)).status, 404);
  assert.equal((await api('conversations?owner=other')).status, 400);
});

test('标题、置顶与归档按本人命令幂等生效，知识库撤权后隐藏全部派生内容', async t => {
  let allowed = true;
  const { api, list, create } = await start(t, {
    knowledge: { resolve: () => allowed ? [{ fileId: 'a', versionId: 'v2' }] : undefined },
  });
  const old = await create('会议', undefined, { mode: 'knowledgeBases', knowledgeBaseIds: ['docs'] });
  await create('计划');
  const path = old.path + '/changes';
  const change = { requestId: 'a', title: '复盘', pinned: true };
  assert.equal((await api(path, change, 'other')).status, 404);
  for (const patch of [{ title: '  ' }, { pinned: 1 }, { owner: 'other' }, { archived: 'yes' }]) {
    assert.equal((await api(path, { ...change, ...patch })).status, 400);
  }
  assert.equal((await api(path, change)).status, 204);
  assert.equal((await api(path, { ...change, title: '改名' })).status, 409);
  assert.deepEqual((await list()).map(row => row.title), ['复盘', '计划']);
  assert.equal((await list('复盘'))[0].pinned, true);
  assert.equal((await api(path, { requestId: 'b', archived: true, pinned: false })).status, 204);
  assert.equal((await api(path, change)).status, 204);
  assert.equal((await list('会议')).length, 0);
  assert.equal((await list('复盘', true))[0].pinned, false);
  allowed = false;
  assert.deepEqual(await list('', true), []);
  assert.deepEqual(await list('会议', true), []);
  assert.equal((await api(path, change)).status, 403);
  assert.equal((await api(old.path)).status, 403);
  allowed = true;
  assert.equal((await list('会议', true))[0].title, '复盘');
});

test('删除清除本人标题、正文、回答快照和订阅，不能影响其他人', async t => {
  const { api, list, create } = await start(t);
  const mine = await create('准备会议');
  const other = await create('准备会议', 'other');
  assert.equal((await api(other.path, null)).status, 404);
  assert.equal((await api(mine.path, null)).status, 204);
  assert.deepEqual(await list(), []);
  assert.deepEqual(await list('会议'), []);
  assert.equal((await list('会议', false, 'other')).length, 1);
  for (const path of [mine.path, 'runs/' + mine.runId, 'runs/' + mine.runId + '/events']) {
    assert.equal((await api(path)).status, 404);
  }
});

test('持久宿主重启后找回标题、分支正文与原始引用，删除后不可恢复', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL',
}, async t => {
  const { openReadTasks } = await import('@nexus/assistant-core');
  const store = openReadTasks(process.env.ASSISTANT_TEST_DB);
  t.after(() => store.close());
  await store.migrate();
  const owner = randomUUID();
  const connect = () => start(t, { readTasks: { store, plan: () => undefined, visible: async () => true } }, owner);
  const first = await connect();
  const mine = await first.create('E001 上限是多少？', owner, {
    mode: 'selectedOnly', files: [{ fileId: 'sample-manual', versionId: 'v3' }],
  });
  const path = mine.path + '/changes';
  const change = { requestId: 'm', title: '手册校对', pinned: true, archived: true };
  assert.equal((await first.api(path, change)).status, 204);
  const run = 'runs/' + mine.runId;
  const [fact] = (await (await first.api(run)).json()).segments;
  const evidence = run + '/evidence/' + fact.evidenceIds[0];
  await first.close();
  const next = await connect();
  const [hit] = await next.list('75℃', true);
  assert.equal(hit?.title, '手册校对');
  assert.equal(hit.pinned, true);
  assert.equal((await (await next.api(evidence)).json()).locator.line, 3);
  assert.equal((await next.api(path, { ...change, title: '重试' })).status, 409);
  assert.equal((await next.api(mine.path, null)).status, 204);
  await next.close();
  const after = await connect();
  assert.deepEqual(await after.list('', true), []);
  for (const route of [mine.path, run, evidence]) assert.equal((await after.api(route)).status, 404);
});

test('升级后保留已登记的读取任务，重新核验可见性，删除时保留共享处理', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL',
}, async t => {
  const { openReadTasks } = await import('@nexus/assistant-core');
  const store = openReadTasks(process.env.ASSISTANT_TEST_DB);
  t.after(() => store.close());
  await store.migrate();
  const owner = randomUUID();
  const runId = randomUUID();
  const conversationId = randomUUID();
  const share = randomUUID();
  await store.submit({
    userId: owner, assistantId: 'general', requestId: 'q', text: '读取旧资料', model: 'auto', temporary: false,
    conversationId, runId, inputMessageId: randomUUID(), scope: { mode: 'auto' },
    calls: [{ id: 'a', fileId: 'A', versionId: 'v1', share, toolVersion: 'v1', stage: 'parse' }],
  });
  await store.migrate();
  let visible = true;
  const { api, list } = await start(t, { readTasks: {
    store, plan: () => undefined, visible: async () => visible,
  } }, owner);
  const path = 'conversations/' + conversationId;
  assert.equal((await list('旧资料'))[0]?.title, '读取旧资料');
  assert.equal((await api(path, null)).status, 409);
  visible = false;
  assert.deepEqual(await list(), []);
  assert.equal((await api(path)).status, 403);
  visible = true;
  await store.command(owner, runId, 'stop', 'cancel');
  assert.equal((await api(path, null)).status, 204);
  assert.deepEqual(await (await api('tasks')).json(), []);
  assert.equal((await api('runs/' + runId)).status, 404);
  assert.ok((await store.jobs()).some(job => job.share === share));
});
