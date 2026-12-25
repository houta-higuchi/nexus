import test from 'node:test';
import assert from 'node:assert/strict';
import { createAssistantApp } from '@nexus/ai-api';
import { createPersonalMemory } from '@nexus/memory-core';

const reply = '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
const save = { action: 'save', key: 'format', value: '表格', version: 0 };

async function start(t, respond = async () => reply) {
  const attempts = [];
  const app = await createAssistantApp({
    memory: createPersonalMemory(),
    session: async sub => ({ sub, permissions: sub === 'denied' ? [] : ['Assistant.Access'] }),
    send: async request => {
      attempts.push(request);
      return respond(request);
    },
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl();
  const api = (user, path, body) => fetch(url + '/api/ai/' + path, {
    method: body ? 'POST' : 'GET',
    headers: { authorization: 'Bearer ' + user, ...body && { 'content-type': 'application/json' } },
    body: JSON.stringify(body),
  });
  async function create(user = 'lin', assistantId = 'general', temporary = false) {
    const result = await api(user, 'conversations', { requestId: crypto.randomUUID(), assistantId, temporary });
    assert.equal(result.status, 201);
    const { conversationId } = await result.json();
    const path = 'conversations/' + conversationId;
    let parentMessageId;
    return {
      conversationId,
      settings: (body, actor = user) => api(actor, path + '/memory', body),
      async ask(text = '准备会议') {
        const res = await api(user, path + '/messages', {
          requestId: crypto.randomUUID(), text, parentMessageId, intent: 'ask', scope: { mode: 'auto' },
        });
        assert.equal(res.status, 202);
        const run = 'runs/' + (await res.json()).runId;
        await (await api(user, run + '/events')).text();
        const snapshot = await (await api(user, run)).json();
        assert.equal(snapshot.state, 'Completed');
        parentMessageId = snapshot.outputMessageId;
        return attempts.at(-1).parts;
      },
    };
  }
  return create;
}

test('从受信会话确定主体、助手与临时状态，后续会话只在同一用户与助手下使用偏好', async t => {
  const create = await start(t);
  const source = await create();
  assert.equal((await source.settings(save)).status, 200);
  assert.equal((await source.settings(undefined, 'denied')).status, 403);
  assert.equal((await source.settings(save, 'chen')).status, 404);
  assert.equal((await source.settings({ ...save, assistantId: 'writer' })).status, 400);
  const next = await create();
  const sent = await next.ask();
  assert.match(JSON.stringify(sent), /表格/);
  assert.doesNotMatch(JSON.stringify(sent.filter(p => p.kind !== 'user')), /表格/);
  assert.doesNotMatch(JSON.stringify(sent), new RegExp(source.conversationId));
  assert.doesNotMatch(JSON.stringify(await next.ask('请分点回答')), /表格/);
  const temporary = await create('lin', 'general', true);
  assert.equal((await temporary.settings()).status, 403);
  assert.equal((await temporary.settings({ ...save, version: 1, value: '段落' })).status, 403);
  for (const other of [temporary, await create('chen'), await create('lin', 'writer')]) {
    assert.doesNotMatch(JSON.stringify(await other.ask()), /表格/);
  }
  assert.match(JSON.stringify(await next.ask()), /表格/);
});

test('更正、关闭、删除与清空后，实际模型请求与后续会话都不再携带旧值', async t => {
  const create = await start(t);
  const chat = await create();
  let version = 0;
  async function change(action, fields = {}) {
    const response = await chat.settings({ action, ...fields, version });
    assert.equal(response.status, 200);
    const result = await response.json();
    version = result.version;
    return result;
  }
  const preference = value => change('save', { key: 'language', value });
  await preference('日文');
  const next = await create();
  const [item] = (await (await next.settings()).json()).items;
  assert.equal(item.source, chat.conversationId);
  assert.match(JSON.stringify(await next.ask()), /日文/);
  await preference('英文');
  const corrected = JSON.stringify(await next.ask());
  assert.match(corrected, /英文/);
  assert.doesNotMatch(corrected, /日文/);
  await change('disable');
  assert.equal((await chat.settings({ ...save, version })).status, 403);
  assert.doesNotMatch(JSON.stringify(await next.ask()), /英文|日文/);
  await change('enable');
  assert.match(JSON.stringify(await next.ask()), /英文/);
  await change('delete', { key: 'language' });
  assert.doesNotMatch(JSON.stringify(await next.ask()), /英文|日文/);
  await preference('日文');
  const writer = await create('lin', 'writer');
  const stored = await writer.settings({ ...save, version });
  version = (await stored.json()).version;
  assert.match(JSON.stringify(await writer.ask()), /表格/);
  await change('clear');
  assert.deepEqual((await (await writer.settings()).json()).items, []);
  for (const entry of [next, writer, await create()]) {
    assert.doesNotMatch(JSON.stringify(await entry.ask()), /英文|日文|表格/);
  }
});

test('偏好失效后不复用受影响的回答与摘录，保留不依赖历史的祖先', async t => {
  const create = await start(t);
  const chat = await create();
  await chat.ask('不依赖历史的祖先');
  assert.equal((await chat.settings(save)).status, 200);
  await chat.ask('历史依赖标记');
  const before = await chat.ask('正常追问');
  assert.match(JSON.stringify(before), /历史依赖标记/);
  assert.equal((await chat.settings({ action: 'delete', key: 'format', version: 1 })).status, 200);
  const after = JSON.stringify(await chat.ask('继续'));
  assert.match(after, /不依赖历史的祖先/);
  assert.doesNotMatch(after, /历史依赖标记|正常追问|表格/);
});
