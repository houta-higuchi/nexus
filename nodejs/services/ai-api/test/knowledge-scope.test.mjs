import test from 'node:test';
import assert from 'node:assert/strict';
import { createAdminApp, createAssistantApp } from '@nexus/ai-api';
import { createKnowledgeDirectory } from '@nexus/knowledge-core';

function fixture() {
  const rules = [
    { id: 'docs', revision: 2, directory: { id: 'factory', subtree: true },
      tags: { match: 'all', ids: ['device', 'guide'] }, types: ['txt'] },
    { id: 'backup', revision: 1, directory: { id: 'storage', subtree: false } },
    { id: 'tags', revision: 1, tags: { match: 'any', ids: ['device', 'record'] } },
  ];
  const manual = {
    fileId: 'manual', type: 'txt', directories: [['factory', 'line'], ['storage']], tags: ['device', 'guide'],
    current: 'v3', formal: 'v2', versions: ['v3', 'v2', 'v1'], origin: 'file',
  };
  const files = [manual, { ...manual, fileId: 'draft', origin: 'temporary' },
    { ...manual, fileId: 'answer', origin: 'generated' }, { ...manual, fileId: 'except' },
    { ...manual, fileId: 'extra', directories: [], tags: [] },
    { ...manual, fileId: 'wrong-tag', directories: [['factory']], tags: ['guide'] }];
  const bases = [
    { id: 'line', name: '产线', policy: 'current', rules, include: ['extra', 'except'], exclude: ['except'] },
    { id: 'valid', name: '正式', policy: 'formal', rules, include: [], exclude: ['except'] },
    { id: 'old', name: '历史', policy: { fixed: { manual: 'v1' } }, rules, include: [], exclude: [] },
    { id: 'restricted', name: '受限资料', policy: 'current', rules, include: [], exclude: [] },
  ];
  const allowed = ['line', 'valid', 'old'];
  const knowledge = createKnowledgeDirectory(() => ({ files, bases }), {
    managesBase: (sub, id) => sub === 'admin' && allowed.includes(id),
    readsMetadata: (sub, file) => sub === 'admin' && ['manual', 'extra'].includes(file),
    allowsBase: (sub, assistantId, id) => sub === 'lin' && assistantId === 'general' && allowed.includes(id),
    allowsVersion: (_sub, _assistantId, fileId) => fileId !== 'extra',
  });
  return { knowledge, allowed, manual };
}

async function connect(t, app) {
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl();
  return (path, token = 'lin', data) => fetch(url + '/api/' + path, {
    method: data ? 'POST' : 'GET',
    headers: { authorization: 'Bearer ' + token, 'content-type': 'application/json' },
    body: JSON.stringify(data),
  });
}

test('管理入口复核权限并按受控配置展示有效来源、版本与最终成员', async t => {
  const { knowledge, manual } = fixture();
  const request = await connect(t, await createAdminApp({
    session: async sub => ({ sub, permissions: sub === 'admin' ? ['AiAdmin.Access', 'AiAdmin.Knowledge.Manage'] : ['AiAdmin.Access'] }),
    knowledge,
  }));
  const path = 'ai-admin/knowledge-bases/line/members';
  assert.equal((await request(path)).status, 403);
  assert.equal((await request(path.replace('line', 'restricted'), 'admin')).status, 403);
  const read = async () => (await request(path, 'admin')).json();
  const members = await read();
  assert.deepEqual(members.map(m => m.fileId), ['manual', 'extra']);
  assert.deepEqual(members[0].sources.map(s => s.ruleId), ['docs', 'backup', 'tags']);
  assert.deepEqual(members[1].sources, [{ explicit: true }]);
  const versions = [];
  for (const id of ['line', 'valid', 'old']) {
    const [member] = await (await request('ai-admin/knowledge-bases/' + id + '/members', 'admin')).json();
    versions.push(member.versionId);
  }
  assert.deepEqual(versions, ['v3', 'v2', 'v1']);
  manual.directories.pop();
  assert.deepEqual((await read())[0].sources.map(s => s.ruleId), ['docs', 'tags']);
  manual.directories = [];
  assert.deepEqual((await read())[0].sources.map(s => s.ruleId), ['tags']);
  manual.tags = [];
  assert.deepEqual((await read()).map(m => m.fileId), ['extra']);
});

test('单库、多库和全部授权库均只交付有权版本，历史、重试和回放重新检查', async t => {
  const { knowledge, allowed } = fixture();
  const attempts = [];
  const request = await connect(t, await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    knowledge,
    send: async request => {
      attempts.push(JSON.stringify(request.parts));
      return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
    },
  }));
  const [general, writer] = await (await request('ai/assistants')).json();
  assert.deepEqual(general.knowledgeBases.map(item => item.name), ['产线', '正式', '历史']);
  assert.deepEqual(writer.knowledgeBases, []);
  assert.doesNotMatch(await (await request('ai/assistants', 'chen')).text(), /产线|正式|历史|受限资料/);
  const ids = general.knowledgeBases.map(item => item.id);
  const create = await request('ai/conversations', 'lin', { requestId: 'create', assistantId: 'general' });
  const path = 'ai/conversations/' + (await create.json()).conversationId;
  const ask = (knowledgeBaseIds, text = 'question', parentMessageId) => request(path + '/messages', 'lin', {
    requestId: text, intent: 'ask', text, parentMessageId, scope: { mode: 'knowledgeBases', knowledgeBaseIds },
  });
  for (const invalid of [[], ['line', 'line'], [1]]) assert.equal((await ask(invalid)).status, 400);
  for (const id of ['restricted', 'unknown']) {
    const denied = await ask(['line', id]);
    assert.equal(denied.status, 403);
    assert.deepEqual(await denied.json(), { statusCode: 403 });
  }
  let parent;
  const run = async (bases, text) => {
    const accepted = await ask(bases, text, parent);
    assert.equal(accepted.status, 202);
    const path = 'ai/runs/' + (await accepted.json()).runId;
    const stream = await (await request(path + '/events')).text();
    assert.doesNotMatch(stream, /受限资料/);
    const result = await (await request(path)).json();
    assert.equal(result.state, 'Completed');
    parent = result.outputMessageId;
    return path;
  };
  const all = await run(ids, 'wide');
  assert.match(attempts[0], /manual.*v3.*v2.*v1/);
  await run(['line', 'valid'], 'both');
  assert.match(attempts[1], /manual.*v3.*v2/);
  assert.doesNotMatch(attempts[1], /wide|v1/);
  await run(['valid'], 'single');
  assert.match(attempts[2], /manual.*v2/);
  assert.doesNotMatch(attempts[2], /both|v3|v1/);
  assert.doesNotMatch(attempts.join(''), /extra|draft|answer|except|restricted|受限资料/);
  assert.deepEqual((await (await request(path)).json()).turns[0].scope.knowledgeBaseIds, ids);
  allowed.pop();
  for (const url of [path, all, all + '/events']) assert.equal((await request(url)).status, 403);
  assert.equal((await ask(ids, 'wide')).status, 403);
  assert.equal(attempts.length, 3);
});

test('指定库只向获准手册版本开放引用，撤销版本后禁止核验', async t => {
  const { manual, knowledge } = fixture();
  manual.fileId = 'sample-manual';
  const request = await connect(t, await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }), knowledge,
  }));
  const conversation = await request('ai/conversations', 'lin', { requestId: 'demo', assistantId: 'general' });
  const path = 'ai/conversations/' + (await conversation.json()).conversationId;
  const submitted = await request(path + '/messages', 'lin', {
    requestId: 'read', intent: 'ask', text: 'E001 上限是多少？', scope: { mode: 'knowledgeBases', knowledgeBaseIds: ['line'] },
  });
  assert.equal(submitted.status, 202);
  const run = 'ai/runs/' + (await submitted.json()).runId;
  await (await request(run + '/events')).text();
  const [fact] = (await (await request(run)).json()).segments;
  assert.equal(fact?.text, 'E001 上限为 75℃。');
  const evidence = run + '/evidence/' + fact.evidenceIds[0];
  assert.equal((await (await request(evidence)).json()).locator.line, 3);
  manual.current = 'v2';
  assert.equal((await request(evidence)).status, 403);
});

test('原范围没有可复用证据时提示重新分析，确认后按库的当前版重查，不复述旧回答', async t => {
  const { manual, knowledge } = fixture();
  manual.fileId = 'sample-manual';
  manual.current = 'v2';
  const request = await connect(t, await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }), knowledge,
  }));
  const created = await request('ai/conversations', 'lin', { requestId: 'open', assistantId: 'general' });
  const path = 'ai/conversations/' + (await created.json()).conversationId + '/messages';
  const submit = body => request(path, 'lin', { requestId: crypto.randomUUID(), ...body });
  const finish = async response => {
    assert.equal(response.status, 202);
    const run = 'ai/runs/' + (await response.json()).runId;
    await (await request(run + '/events')).text();
    return (await request(run)).json();
  };
  const original = await finish(await submit({
    intent: 'ask', text: 'E001 上限？', scope: { mode: 'knowledgeBases', knowledgeBaseIds: ['line'] },
  }));
  assert.equal(original.segments[0].evidenceIds.length, 0);
  const parentMessageId = original.outputMessageId;
  const rejected = await submit({ intent: 'regenerate', parentMessageId });
  assert.equal(rejected.status, 409);
  assert.equal((await rejected.json()).code, 'reanalyze');
  manual.current = 'v3';
  const fresh = await finish(await submit({ intent: 'reanalyze', parentMessageId }));
  assert.equal(fresh.segments[0].text, 'E001 上限为 75℃。');
  const target = 'ai/runs/' + fresh.runId + '/evidence/' + fresh.segments[0].evidenceIds[0];
  assert.equal((await (await request(target)).json()).source.versionId, 'v3');
  manual.current = 'v2';
  assert.equal((await submit({ intent: 'regenerate', parentMessageId: fresh.outputMessageId })).status, 403);
});
