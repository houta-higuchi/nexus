import test from 'node:test';
import assert from 'node:assert/strict';
import { openPersonalMemory } from '@nexus/memory-core';

const database = process.env.ASSISTANT_TEST_DB;
test('PostgreSQL 重启恢复偏好，并发写入保留一次修订，跨实例清空立即生效', {
  skip: !database && '需要隔离 PostgreSQL',
}, async t => {
  const scope = { userId: crypto.randomUUID(), assistantId: 'general', conversationId: 'source', temporary: false };
  const first = openPersonalMemory(database);
  try {
    await first.migrate();
    await first.change(scope, { action: 'save', key: 'format', value: '表格', version: 0 });
  } finally { await first.close(); }

  const left = openPersonalMemory(database);
  const right = openPersonalMemory(database);
  t.after(() => Promise.all([left.close(), right.close()]));
  assert.equal((await left.recall(scope, '会议准备'))[0].value, '表格');
  const updates = await Promise.allSettled([left, right].map(store =>
    store.change(scope, { action: 'save', key: 'format', value: '段落', version: 1 })));
  assert.equal(updates.filter(result => result.status === 'fulfilled').length, 1);
  assert.equal(updates.find(result => result.status === 'rejected').reason.status, 409);
  assert.deepEqual((await left.recall(scope, '会议准备')).map(item => item.value), ['段落']);
  await right.change(scope, { action: 'clear', version: 2 });
  assert.deepEqual(await left.recall(scope, '会议准备'), []);
});

test('提取开关和来源随当前修订持久化，跨实例确认后仍需逐次复核来源', {
  skip: !database && '需要隔离 PostgreSQL',
}, async t => {
  let allowed = true;
  const scope = { userId: crypto.randomUUID(), assistantId: 'general', conversationId: 'source',
    temporary: false, allowsSource: () => allowed };
  const first = openPersonalMemory(database);
  const second = openPersonalMemory(database);
  t.after(() => Promise.all([first.close(), second.close()]));
  await first.migrate();
  await first.change(scope, { action: 'startExtraction', version: 0 });
  const job = await second.prepareExtraction(scope, { runId: 'turn', text: '我习惯用英文回答', sensitive: false });
  await job();
  assert.equal((await first.settings(scope)).items[0].sourceRunId, 'turn');
  await first.change(scope, { action: 'confirm', version: 2, key: 'language' });
  assert.equal((await second.recall(scope, '会议'))[0].value, '英文');
  allowed = false;
  assert.deepEqual(await second.recall(scope, '会议'), []);
});
