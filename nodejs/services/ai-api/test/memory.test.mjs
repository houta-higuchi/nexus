import test from 'node:test';
import assert from 'node:assert/strict';
import { createAssistantApp } from '@nexus/ai-api';
import { createPersonalMemory } from '@nexus/memory-core';

const reply = '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
const save = { action: 'save', key: 'format', value: '表格', version: 0 };

async function start(t, respond = async () => reply, options = {}) {
  const attempts = [];
  const app = await createAssistantApp({
    memory: createPersonalMemory(),
    ...options,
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
      async profile() { return (await this.settings()).json(); },
      async ask(text = '准备会议', scope = { mode: 'auto' }, branch = {}, expected = 'Completed') {
        const res = await api(user, path + '/messages', {
          requestId: crypto.randomUUID(), text, parentMessageId, intent: 'ask', scope, ...branch,
        });
        assert.equal(res.status, 202);
        const run = 'runs/' + (await res.json()).runId;
        await (await api(user, run + '/events')).text();
        const snapshot = await (await api(user, run)).json();
        assert.equal(snapshot.state, expected);
        this.last = snapshot;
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

async function candidate(chat) {
  for (let i = 0; i < 50; i++) {
    const profile = await chat.profile();
    if (profile.items.some(item => item.status === 'pending')) return profile;
    await new Promise(resolve => setTimeout(resolve, 20));
  }
  assert.fail('没有待确认的偏好');
}

test('异步候选仅来自允许提取的普通用户消息，待确认内容不经历史或个人偏好进入模型', async t => {
  const create = await start(t);
  const chat = await create();
  await chat.ask('我习惯用日文回答');
  assert.equal((await chat.settings({ action: 'startExtraction', version: 0 })).status, 200);
  const temporary = await create('lin', 'general', true);
  await temporary.ask('我习惯用日文回答');
  await chat.ask('机密文件。我习惯用日文回答');
  const source = await create();
  await source.ask('我习惯用表格回答');
  const { version, items } = await candidate(source);
  assert.equal(items.length, 1);
  assert.equal(items[0].sourceRunId, source.last.runId);
  assert.equal(items[0].source, source.conversationId);
  assert.equal(items[0].status, 'pending');
  assert.doesNotMatch(JSON.stringify(await source.ask()), /表格/);
  assert.doesNotMatch(JSON.stringify(await (await create()).ask()), /表格/);
  const res = await source.settings({ action: 'confirm', key: 'format', version });
  assert.equal(res.status, 200);
  assert.equal((await res.json()).items[0].candidateRevision, items[0].revision);
  assert.match(JSON.stringify(await (await create()).ask()), /表格/);
});

test('从 A、B 缩到 A，切换分支和撤销 B 后，仅 A 的偏好与历史可进入模型', async t => {
  let revoked = false;
  const knowledge = {
    list: () => [],
    resolve: (_sub, _assistant, ids) => ids.filter(id => !revoked || id !== 'B')
      .map(fileId => ({ fileId: fileId + '-来源', versionId: 'v1' })),
    allowsPreferenceExtraction: (_sub, _assistant, files) =>
      files.every(file => ['A-来源', 'B-来源'].includes(file.fileId)),
  };
  const create = await start(t, undefined, { knowledge });
  const from = (...knowledgeBaseIds) => ({ mode: 'knowledgeBases', knowledgeBaseIds });
  const chat = await create();
  await chat.settings({ action: 'startExtraction', version: 0 });
  await (await create()).ask('我习惯用简洁回答', from('sensitive'));
  for (const [id, key, value] of [['A', 'format', '表格'], ['B', 'language', '日文']]) {
    const source = await create();
    await source.ask('我习惯用' + value + '回答', from(id));
    const { items, version } = await candidate(source);
    assert.deepEqual(items.filter(item => item.status === 'pending').map(item => item.key), [key]);
    assert.equal((await source.settings({ action: 'confirm', version, key })).status, 200);
  }
  const wide = from('A', 'B');
  const narrow = from('A');
  await chat.ask('A 独立祖先', narrow);
  const parentMessageId = chat.last.outputMessageId;
  const both = JSON.stringify(await chat.ask('受限标记' + 'x'.repeat(7000), wide));
  const editMessageId = chat.last.inputMessageId;
  assert.match(both, /表格/);
  assert.match(both, /日文/);
  const summary = JSON.stringify(await chat.ask('派生结论' + 'y'.repeat(7000), wide));
  assert.match(summary, /早期问答摘录.*受限标记/);
  function onlyA(parts) {
    const value = JSON.stringify(parts);
    assert.doesNotMatch(value, /日文|B-来源|受限标记|派生结论|简洁/);
    assert.match(value, /表格/);
    assert.match(value, /A 独立祖先/);
  }
  onlyA(await chat.ask('收窄', narrow));
  revoked = true;
  onlyA(await chat.ask('编辑分支', narrow, { parentMessageId, editMessageId }));
  onlyA(await chat.ask('再查可用资料', wide));
  assert.deepEqual((await chat.profile()).items.map(item => item.value), ['表格']);
});

test('模型等待额度期间停用偏好，已组装的历史与偏好不能送出', async t => {
  const { createModelLedger } = await import('@nexus/model-core');
  const ledger = createModelLedger();
  const memory = createPersonalMemory();
  let invalidate;
  let sends = 0;
  const create = await start(t, async () => { sends++; return reply; }, {
    memory,
    ledger: { ...ledger, async execute(...args) {
      await invalidate?.();
      return ledger.execute(...args);
    } },
  });
  const chat = await create();
  await chat.settings(save);
  await chat.ask('由偏好派生');
  invalidate = async () => {
    assert.equal((await chat.settings({ action: 'invalidate', key: 'format', version: 1 })).status, 200);
  };
  await chat.ask('普通追问', undefined, {}, 'Failed');
  assert.equal(sends, 1);
});

test('旧版手册预热检索后撤权，实际多轮模型请求排除该版和由它确认的偏好', async t => {
  const { comparisonDemo } = await import('./comparison-demo.mjs');
  const demo = await comparisonDemo();
  t.after(() => demo.close());
  const sent = [];
  const create = await start(t, async request => {
    sent.push(request.parts);
    const result = request.parts.findLast(part => part.kind === 'result');
    if (!result) return [{ id: 'retrieve', name: 'searchKnowledge', args: {} }];
    const { sources } = JSON.parse(JSON.parse(result.content).text);
    return JSON.stringify(sources.map(({ excerpt, evidenceId }) => ({
      kind: 'fact', text: excerpt, evidenceIds: [evidenceId],
    })));
  }, {
    retrieval: demo.options.retrieval,
    knowledge: { ...demo.options.knowledge, allowsPreferenceExtraction: () => true },
  });
  const previous = { mode: 'knowledgeBases', knowledgeBaseIds: ['previous'] };
  const both = { mode: 'knowledgeBases', knowledgeBaseIds: ['previous', 'current'] };
  const source = await create();
  await source.settings({ action: 'startExtraction', version: 0 });
  await source.ask('我习惯用日文回答', previous);
  const { version } = await candidate(source);
  assert.equal((await source.settings({ action: 'confirm', key: 'language', version })).status, 200);
  const warm = JSON.stringify(await (await create()).ask('E001 上限', both));
  assert.match(warm, /旧机组/);
  assert.match(warm, /日文/);
  demo.blocked.add('v2');
  sent.length = 0;
  await (await create()).ask('E001 上限', both);
  assert.equal(sent.length, 2);
  assert.match(JSON.stringify(sent), /新机组/);
  assert.doesNotMatch(JSON.stringify(sent), /旧机组|70℃|日文/);
});

test('回环样例仅允许会议记录，编辑同范围的兄弟分支也隔离推断来源', async t => {
  const { knowledge } = await import('./knowledge-demo.mjs');
  const create = await start(t, undefined, { knowledge });
  const notes = { mode: 'knowledgeBases', knowledgeBaseIds: ['notes'] };
  const source = await create();
  await source.settings({ action: 'startExtraction', version: 0 });
  await (await create()).ask('我习惯用日文回答', { mode: 'knowledgeBases', knowledgeBaseIds: ['repair'] });
  await source.ask('我习惯用分点回答', notes);
  const editMessageId = source.last.inputMessageId;
  const { items, version } = await candidate(source);
  assert.deepEqual(items.map(item => item.value), ['分点']);
  assert.equal((await source.settings({ action: 'confirm', version, key: 'format' })).status, 200);
  assert.match(JSON.stringify(await source.ask('会议', notes)), /分点/);
  assert.doesNotMatch(JSON.stringify(await source.ask('编辑', notes, { editMessageId, parentMessageId: undefined })), /分点/);
});
