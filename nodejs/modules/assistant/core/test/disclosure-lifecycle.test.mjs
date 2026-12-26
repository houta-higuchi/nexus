import test from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { openFileLaunches } from '@nexus/assistant-core';

const db = process.env.FILE_JOBS_TEST_URL;
const config = { tenant: 'factory', assistantId: 'manual' };

test('删除普通会话、结束临时会话后另一设备和重启进程仍按同版首次交付计量', { skip: !db }, async t => {
  const user = randomUUID();
  const item = { fileId: randomUUID(), versionId: randomUUID() };
  const part = (start, length) => ({ ...item, start, visible: 1000, mapping: 'txt-v1', text: '甲'.repeat(length) });
  const device = (settings = config) => {
    const store = openFileLaunches(db, settings);
    t.after(store.close);
    return store;
  };
  const first = device();
  const second = device();
  await first.migrate();
  const metadata = async version => ({ ...version, fileName: 'text', version: 1, type: 'text/plain' });
  async function start(client, temporary) {
    const launch = await client.issue(user, { requestId: randomUUID(), assistantId: 'manual', items: [item] });
    const view = await client.redeem(user, launch.launchId, temporary, metadata);
    return view.conversationId;
  }
  const ordinary = await start(first, false);
  const temporary = await start(second, true);
  const claims = await Promise.all([first, second].map(d => d.reserve(user, [[part(0, 80)]])));
  assert.equal(claims.filter(r => r.allowed[0]).length, 1);
  for (const claim of claims) await claim.finish('sent');
  assert.equal(await first.remove(randomUUID(), ordinary, metadata), false);
  assert.equal(await first.remove(user, ordinary, async () => null), false);
  assert.equal(await first.remove(user, ordinary, metadata), true);
  assert.equal(await second.read(user, ordinary, metadata), null);
  const overlap = await Promise.all([first, second].map((d, i) => d.reserve(user, [[part(60 + i, 40 - i)]])));
  assert.equal(overlap.filter(r => r.allowed[0]).length, 1);
  for (const claim of overlap) await claim.finish('sent');
  assert.equal(await second.remove(user, temporary, metadata), true);
  assert.equal(await first.read(user, temporary, metadata), null);
  await first.close();
  await second.close();
  const restarted = device();
  await start(restarted, false);
  const replay = await restarted.reserve(user, [[part(20, 80)], [part(100, 1)]]);
  assert.deepEqual(replay.allowed, [true, false]);
  const otherTenant = device({ ...config, tenant: 'other' });
  assert.deepEqual((await otherTenant.reserve(user, [[part(100, 1)]])).allowed, [true]);
  assert.deepEqual((await restarted.reserve(randomUUID(), [[part(100, 1)]])).allowed, [true]);
  assert.deepEqual((await restarted.reserve(user, [[{ ...part(100, 1), versionId: randomUUID() }]])).allowed, [true]);
});

test('清理只查询受信租户账本中的版本，错误双 ID 不删，永久确认幂等清理同版所有主体', { skip: !db }, async t => {
  const { cleanupDisclosures } = await import('@nexus/assistant-core');
  const tenant = randomUUID();
  const store = openFileLaunches(db, { ...config, tenant });
  t.after(store.close);
  await store.migrate();
  const fileId = randomUUID();
  const item = { fileId, versionId: randomUUID() };
  const keep = { fileId, versionId: randomUUID() };
  const sample = { visible: 10, mapping: 'txt', start: 0, text: '甲' };
  for (const user of [randomUUID(), randomUUID()]) {
    const reservation = await store.reserve(user, [[{ ...item, ...sample }], [{ ...keep, ...sample }]]);
    await reservation.finish('sent');
  }
  const checked = [];
  const cleanup = predicate => cleanupDisclosures(db, tenant, {
    async authorize() {},
    async check(version) { checked.push(version); return predicate(version); },
  });
  await assert.rejects(cleanup(() => ({ ...item, versionId: randomUUID(), retired: true })));
  const removed = await Promise.all([1,2].map(() => cleanup(version => ({
    ...version, retired: version.versionId === item.versionId,
  }))));
  assert.equal(removed[0] + removed[1], 2);
  checked.length = 0;
  assert.equal(await cleanup(version => ({ ...version, retired: false })), 0);
  assert.deepEqual(checked, [keep]);
});
