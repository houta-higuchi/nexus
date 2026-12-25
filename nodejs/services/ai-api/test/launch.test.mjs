import test from 'node:test';
import assert from 'node:assert/strict';
import { createAssistantApp } from '@nexus/ai-api';
import * as assistant from '@nexus/assistant-core';

const manual = { fileId: 'manual', versionId: 'v3' };
const record = { fileId: 'log', versionId: 'v1' };
const files = [manual, record];
const selection = { mode: 'selectedOnly', files };
const context = { sub: 'lin', source: 'File', target: 'Assistant', files };

async function host(t, launches) {
  const attempts = [];
  const app = await createAssistantApp({
    launches,
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    async send(request) {
      attempts.push(request);
      return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
    },
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl();
  const api = (path, data, sub = 'lin') => fetch(url + '/api/ai/' + path, {
    method: data ? 'POST' : 'GET',
    headers: { authorization: 'Bearer ' + sub, ...data && { 'content-type': 'application/json' } },
    body: JSON.stringify(data),
  });
  const create = (launchId, sub, changes) => api('conversations', {
    requestId: 'open', assistantId: 'general', launchId, ...changes,
  }, sub);
  const ask = (path, scope) => api(path + '/messages', {
    requestId: 'q1', text: '准备会议', intent: 'ask', scope,
  });
  return { api, create, ask, attempts };
}

function title(sub, { fileId, versionId }) {
  if (sub !== 'lin') return;
  if (fileId === 'manual' && versionId === 'v3') return '合成手册';
  if (fileId === 'log' && versionId === 'v1') return '合成记录';
}

test('受信来源创建短期选择，登录后核验两份资料，提交到模型仍是指定版本', async t => {
  const launches = assistant.syntheticLaunches(title);
  const launchId = launches.issue(context);
  const { api, create, ask, attempts } = await host(t, launches);
  const created = await create(launchId);
  assert.equal(created.status, 201);
  const path = 'conversations/' + (await created.json()).conversationId;
  assert.deepEqual((await (await api(path)).json()).launchFiles, [
    { ...manual, title: '合成手册' }, { ...record, title: '合成记录' },
  ]);
  const submitted = await ask(path, selection);
  assert.equal(submitted.status, 202);
  await (await api('runs/' + (await submitted.json()).runId + '/events')).text();
  assert.equal(attempts.length, 1);
  assert.match(JSON.stringify(attempts[0].parts), /manual.*v3.*合成手册.*log.*v1.*合成记录/);
  assert.deepEqual((await (await api(path)).json()).turns[0].scope, selection);
});

test('只认受信来源、目标和原主体，失效或过期的标识不能创建会话', async t => {
  let clock = 0;
  let available = true;
  const launches = assistant.syntheticLaunches((_sub, file) => available && title('lin', file), () => clock);
  const { create } = await host(t, launches);
  const id = launches.issue(context);
  assert.equal((await create(id, 'chen')).status, 403);
  for (const patch of [
    { source: 'Unknown' }, { target: 'Admin' }, { sub: '' },
    { files: [] }, { files: [manual, manual] }, { files: [{ fileId: 'manual' }] },
    { files: [{ ...manual, versionId: 'latest' }] },
  ]) assert.throws(() => launches.issue({ ...context, ...patch }));
  for (const patch of [{ sub: 'lin' }, { source: 'File' }, { target: 'Assistant' }, { files }]) {
    assert.equal((await create(id, 'lin', patch)).status, 400);
  }
  available = false;
  assert.equal((await create(id)).status, 403);
  available = true;
  clock = 120_000;
  assert.equal((await create(id)).status, 403);
  assert.equal((await create('forged')).status, 403);
  const closed = await host(t);
  assert.equal((await closed.create(launches.issue(context))).status, 403);
});

test('启动会话拒绝空范围、扩大、替换和撤权后的新操作，均不调用模型', async t => {
  let revoked = false;
  const launches = assistant.syntheticLaunches((sub, file) => {
    if (revoked && file.fileId === 'log') throw Error('受保护的授权故障');
    return title(sub, file);
  });
  const { api, create, ask, attempts } = await host(t, launches);
  const id = launches.issue(context);
  const created = await (await create(id)).json();
  assert.deepEqual(await (await create(id)).json(), created);
  assert.equal((await create(undefined)).status, 409);
  const path = 'conversations/' + created.conversationId;
  for (const scope of [
    undefined, { mode: 'auto' }, { mode: 'selectedOnly', files: [] },
    { mode: 'selectedOnly', files: [manual] },
    { mode: 'selectedOnly', files: [manual, { fileId: 'log' }] },
    { mode: 'selectedOnly', files: [manual, { ...record, fileId: 'private' }] },
    { mode: 'selectedOnly', files: [{ ...manual, versionId: 'v4' }, record] },
  ]) assert.equal((await ask(path, scope)).status, 400);
  revoked = true;
  for (const response of [await ask(path, selection), await api(path), await create(id)]) {
    assert.equal(response.status, 403);
    assert.doesNotMatch(await response.text(), /合成手册|合成记录|受保护/);
  }
  assert.deepEqual(attempts, []);
});
