import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import test from 'node:test';
import { createAssistantApp } from '@nexus/ai-api';
import { openReadTasks } from '@nexus/assistant-core';

const database = process.env.ASSISTANT_TEST_DB;
test('从个人会话进入等待，重启 API 后补充和返回，完成通知仅本人可确认', {
  skip: !database && '需要隔离 PostgreSQL',
}, async t => {
  const tasks = openReadTasks(database);
  t.after(() => tasks.close());
  await tasks.migrate();
  const owner = randomUUID();
  const share = randomUUID();
  let visible = true;
  async function start() {
    const app = await createAssistantApp({
      session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
      readTasks: {
        store: tasks,
        plan: () => [{ fileId: 'A', versionId: 'v1', share, toolVersion: 'v1', id: 'a', stage: 'index' }],
        visible: async () => visible,
      },
    });
    await app.listen(0, '127.0.0.1');
    const url = await app.getUrl();
    return {
      close: () => app.close(),
      api: (path, data, token = owner) => fetch(url + '/api/ai/' + path, {
        method: data ? 'POST' : 'GET',
        headers: { authorization: 'Bearer ' + token, ...data && { 'content-type': 'application/json' } },
        body: JSON.stringify(data),
      }),
    };
  }
  const first = await start();
  const { conversationId } = await (await first.api('conversations', { assistantId: 'general', requestId: 'c' })).json();
  const path = 'conversations/' + conversationId;
  const ask = { intent: 'ask', text: '对照', scope: { mode: 'auto' }, requestId: 'q' };
  const { runId } = await (await first.api(path + '/messages', ask)).json();
  await first.close();
  const { api, close } = await start();
  t.after(close);
  const read = async (route, data) => (await api(route, data)).json();
  assert.equal((await read('runs/' + runId)).state, 'WaitingForTask');
  assert.equal((await read(path + '/messages', ask)).runId, runId);
  assert.equal((await api(path + '/messages', { ...ask, requestId: 'other' })).status, 409);
  assert.deepEqual(await (await api('tasks', undefined, 'guest')).json(), []);
  assert.equal((await api('runs/' + runId, undefined, 'guest')).status, 404);
  assert.equal((await api('runs/' + runId + '/commands', { requestId: 's', action: 'steer', text: '白班' })).status, 202);
  await tasks.reconcile({
    check: async req => ({ subject: req.userId, allowed: true, remaining: 1 }),
    lookup: async call => ({ status: 'ready', versionId: call.versionId, text: '合成' }),
    resume: async req => '答复 ' + req.additions.join(),
  }, runId);
  const [done] = await read('tasks');
  assert.equal(done.unread, true);
  assert.equal(done.conversationId, conversationId);
  assert.equal((await read(path)).turns[0].segments[0].text, '答复 白班');
  assert.equal((await api('tasks/' + runId + '/ack', {}, 'guest')).status, 404);
  assert.equal((await api('tasks/' + runId + '/ack', {})).status, 204);
  assert.equal((await read('tasks'))[0].unread, false);
  const feedback = { requestId: 'report', category: 'other' };
  const target = 'runs/' + runId + '/feedback';
  assert.equal((await api(target, feedback)).status, 201);
  visible = false;
  assert.equal((await api(target, feedback)).status, 403);
  assert.equal((await api(path)).status, 403);
  assert.deepEqual(await read('tasks'), []);
});
