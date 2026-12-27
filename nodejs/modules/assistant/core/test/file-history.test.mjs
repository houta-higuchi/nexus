import test from 'node:test';
import { spawnSync } from 'node:child_process';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { openFileLaunches } from '@nexus/assistant-core';

const db = process.env.FILE_JOBS_TEST_URL;

test('搜获准分支的最新命中，撤掉比较来源后仍能读独立结果，不返回临时记录或原文', { skip: !db }, async t => {
  const actor = randomUUID();
  const store = openFileLaunches(db, { tenant: randomUUID(), assistantId: 'manual' });
  t.after(store.close);
  await store.migrate();
  const allowed = { fileId: randomUUID(), versionId: randomUUID() };
  const privateFile = { fileId: randomUUID(), versionId: randomUUID() };
  async function create(items, text, temporary = false) {
    const binding = await store.issue(actor, { requestId: randomUUID(), assistantId: 'manual', items });
    const { conversationId } = await store.redeem(actor, binding.launchId, temporary, async item => ({
      ...item, fileName: '内部手册', version: 1, type: 'text/plain',
    }));
    const answer = () => store.answer(actor, conversationId, {
      requestId: randomUUID(), intent: 'ask', text, scope: { mode: 'selectedOnly', files: items },
    }, async () => ({ segments: [{ kind: 'fact', text: '温度为 73℃。', citations: [], evidenceIds: [] }], sources: [] }));
    await answer();
    return { conversationId, branch: (await answer()).runId };
  }
  const safe = await create([allowed], '独立结果');
  await create([allowed, privateFile], '比较标题');
  await create([allowed], '临时会话', true);
  assert.equal((await store.search(actor, '73℃', async () => true)).length, 2);
  const current = async items => items.length === 1;
  const row = (await store.search(actor, '73℃', current)).at(0);
  assert.deepEqual(row, { ...safe, title: '独立结果', snippet: '温度为 73℃。', archived: false,
    pinned: false, updatedAt: row.updatedAt });
  assert.ok(Number.isSafeInteger(row.updatedAt) && row.updatedAt > 0);
  assert.deepEqual(await store.search(actor, '比较标题', current), []);
  assert.deepEqual(await store.search(randomUUID(), '', async () => true), []);
  await assert.rejects(store.search(actor, '', async () => { throw Error('授权中断'); }));
});

test('另询新版只能在首次合规交付后搜索，后续查询仍复核固定版本', { skip: !db }, async t => {
  const actor = randomUUID();
  const store = openFileLaunches(db, { tenant: randomUUID(), assistantId: 'manual' });
  t.after(store.close);
  await store.migrate();
  const previous = { fileId: randomUUID(), versionId: randomUUID() };
  const current = { ...previous, versionId: randomUUID() };
  const launch = await store.issue(actor, { requestId: randomUUID(), assistantId: 'manual', items: [previous] });
  const first = await store.redeem(actor, launch.launchId, false, async item => ({
    ...item, fileName: '手册', version: 3, type: 'text/plain',
  }));
  const next = await store.latest(actor, first.conversationId, randomUUID(), current);
  const reply = await store.answer(actor, next.conversationId, { intent: 'ask', text: '新条款',
    requestId: randomUUID(), scope: { mode: 'selectedOnly', files: [current] } },
  async () => ({ segments: [{ kind: 'fact', text: '温度为 65℃。', citations: [], evidenceIds: [] }], sources: [] }));
  const query = () => store.search(actor, '65℃', async items => items[0].versionId === current.versionId);
  assert.deepEqual(await query(), []);
  await store.delivered(actor, [reply.runId]);
  assert.equal((await query())[0].branch, reply.runId);
  assert.deepEqual(await store.search(actor, '65℃', async () => false), []);
});

test('执行中断后按原请求收尾，过期执行无法迟到发布或阻止删除', { skip: !db }, async t => {
  const actor = randomUUID(), realm = { tenant: randomUUID(), assistantId: 'manual' };
  let now = Date.now();
  const original = openFileLaunches(db, realm, () => now);
  const restarted = openFileLaunches(db, realm, () => now);
  t.after(async () => { await original.close(); await restarted.close(); });
  await original.migrate();
  const items = [{ fileId: randomUUID(), versionId: randomUUID() }];
  const metadata = async item => ({ ...item, fileName: '手册', version: 3, type: 'text/plain' });
  const launch = await original.issue(actor, { requestId: randomUUID(), assistantId: 'manual', items });
  const { conversationId } = await original.redeem(actor, launch.launchId, false, metadata);
  const question = { intent: 'ask', requestId: randomUUID(), text: 'E001', scope: { mode: 'selectedOnly', files: items } };
  const interrupted = { ...question, requestId: randomUUID() };
  const child = spawnSync(process.execPath, ['--input-type=module', '--eval', `
    import { readFileSync, writeSync } from 'node:fs';
    import { openFileLaunches } from '@nexus/assistant-core';
    const { realm, actor, conversationId, interrupted, now } = JSON.parse(readFileSync(0, 'utf8'));
    const site = openFileLaunches(process.env.FILE_JOBS_TEST_URL, realm, () => now);
    await site.answer(actor, conversationId, interrupted, async (run, reserve) => {
      await reserve();
      writeSync(1, run);
      process.exit(0);
    });
  `], {
    cwd: new URL('../', import.meta.url), timeout: 15000, encoding: 'utf8',
    input: JSON.stringify({ realm, actor, conversationId, interrupted, now }),
  });
  assert.equal(child.status, 0, child.stderr);
  const start = Promise.withResolvers(), finish = Promise.withResolvers();
  const active = original.answer(actor, conversationId, question, async id => {
    start.resolve(id);
    await finish.promise;
    return { segments: [], sources: [] };
  });
  const run = await start.promise;
  try {
    assert.equal(await restarted.remove(actor, conversationId, metadata), 'busy');
    now += 600000;
    const lost = await restarted.answer(actor, conversationId, interrupted, assert.fail);
    assert.equal(lost?.runId, child.stdout);
    assert.equal((await restarted.run(actor, lost.runId)).snapshot.state, 'Failed');
    const receipt = await restarted.answer(actor, conversationId, question, assert.fail);
    assert.equal(receipt?.runId, run);
    assert.equal((await restarted.run(actor, run)).snapshot.state, 'Failed');
    assert.equal(await restarted.remove(actor, conversationId, metadata), true);
  } finally {
    finish.resolve();
    assert.equal(await active, null);
  }
});

test('模型外发后发布失败，重试同一请求不再外发且保留可核对终态', { skip: !db }, async t => {
  const actor = randomUUID(), realm = { tenant: randomUUID(), assistantId: 'manual' };
  const site = openFileLaunches(db, realm);
  t.after(site.close);
  await site.migrate();
  const items = [{ fileId: randomUUID(), versionId: randomUUID() }];
  const metadata = async item => ({ ...item, fileName: '手册', version: 3, type: 'text/plain' });
  const launch = await site.issue(actor, { requestId: randomUUID(), assistantId: 'manual', items });
  const { conversationId } = await site.redeem(actor, launch.launchId, false, metadata);
  const question = { intent: 'ask', requestId: randomUUID(), text: 'E001', scope: { mode: 'selectedOnly', files: items } };
  let calls = 0, first;
  const submit = () => site.answer(actor, conversationId, question, async (run, reserve) => {
    await reserve();
    calls++;
    first ??= run;
    throw Error('发布失败');
  });
  await assert.rejects(submit(), /发布失败/);
  assert.equal((await submit()).runId, first);
  assert.equal(calls, 1);
  const { snapshot } = await site.run(actor, first);
  assert.equal(snapshot.state, 'Failed');
  assert.deepEqual(snapshot.segments, []);
  assert.equal(await site.answer(actor, conversationId, { ...question, text: '变更' }, assert.fail), null);
});
