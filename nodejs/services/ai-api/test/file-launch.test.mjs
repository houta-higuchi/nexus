import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { openFileLaunches } from '@nexus/assistant-core';

const database = process.env.ASSISTANT_TEST_DB;
test('File 启动绑定隔离租户、主体和助手，120 秒截止，并发重试重新核权', { skip: !database }, async t => {
  let now = Date.now();
  const store = openFileLaunches(database, { tenant: randomUUID(), assistantId: 'manual' }, () => now);
  t.after(() => store.close());
  await store.migrate();
  const actor = randomUUID();
  const data = { requestId: randomUUID(), assistantId: 'manual', items: [{ fileId: randomUUID(), versionId: randomUUID() }] };
  const receipt = await store.issue(actor, data);
  assert.deepEqual(await store.issue(actor, data), receipt);
  assert.equal(await store.issue(actor, { ...data, assistantId: 'other' }), null);
  assert.equal(await store.issue(actor, { ...data, items: [{ ...data.items[0], versionId: randomUUID() }] }), null);
  const second = await store.issue(actor, { ...data, requestId: randomUUID() });
  const slow = await store.issue(actor, { ...data, requestId: randomUUID() });
  const other = openFileLaunches(database, { tenant: randomUUID(), assistantId: 'manual' }, () => now);
  t.after(() => other.close());
  const metadata = async item => ({ ...item, fileName: 'manual', version: 3, type: 'text/plain' });
  const args = [actor, receipt.launchId, false, metadata];
  assert.equal(await other.redeem(...args), null);
  assert.equal(await store.redeem(randomUUID(), receipt.launchId, false, metadata), null);
  assert.equal(await store.redeem(actor, receipt.launchId, false, async item =>
    ({ ...await metadata(item), versionId: randomUUID() })), null);
  assert.equal(await store.redeem(actor, second.launchId, false, async () => null), null);
  now += 119999;
  const [a,b] = await Promise.all([store.redeem(...args), store.redeem(...args)]);
  assert.ok(a.conversationId);
  assert.deepEqual(a,b);
  assert.equal(await store.redeem(actor, slow.launchId, false, async item => {
    now++;
    return metadata(item);
  }), null);
  assert.equal(await store.redeem(actor, second.launchId, false, metadata), null);
  assert.deepEqual(await store.redeem(...args), a);
  assert.equal(await store.redeem(actor, receipt.launchId, true, metadata), null);
  assert.equal(await store.redeem(actor, receipt.launchId, false, async () => null), null);
  assert.equal(await store.read(actor, a.conversationId, async () => null), null);
  assert.equal((await store.read(actor, a.conversationId, metadata)).launchFiles[0].version, 3);
});

test('另询仅锁定一个原文件，重试不另建会话或追到新版', { skip: !database }, async t => {
  const store = openFileLaunches(database, { tenant: randomUUID(), assistantId: 'manual' });
  t.after(() => store.close());
  await store.migrate();
  const actor = randomUUID(), fileId = randomUUID(), requestId = randomUUID();
  const items = [{ fileId, versionId: randomUUID() }, { fileId: randomUUID(), versionId: randomUUID() }];
  const metadata = async item => ({ ...item, fileName: 'manual', version: 3, type: 'text/plain' });
  const receipt = await store.issue(actor, { requestId, assistantId: 'manual', items });
  const { conversationId } = await store.redeem(actor, receipt.launchId, false, metadata);
  const next = { fileId, versionId: randomUUID() };
  const latest = (item = next) => store.latest(actor, conversationId, requestId, item);
  assert.equal(await latest({ ...next, fileId: randomUUID() }), null);
  const [a, b] = await Promise.all([latest(), latest()]);
  assert.ok(a.conversationId && a.conversationId !== conversationId);
  assert.deepEqual(a, b);
  assert.equal(await latest({ ...next, versionId: randomUUID() }), null);
  assert.deepEqual((await store.read(actor, a.conversationId, metadata)).launchFiles, [await metadata(next)]);
  assert.equal((await store.read(actor, conversationId, metadata)).launchFiles.length, 2);
});
