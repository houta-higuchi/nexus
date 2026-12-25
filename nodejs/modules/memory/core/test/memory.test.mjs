import test from 'node:test';
import assert from 'node:assert/strict';
import { createPersonalMemory } from '@nexus/memory-core';

const scope = { userId: 'lin', assistantId: 'general', conversationId: 'source', temporary: false };
const save = { action: 'save', key: 'format', value: '表格', version: 0 };
test('只保存本人显式选择的显示偏好，当前指令优先，修订阻止旧标签页恢复过期值', async () => {
  const memory = createPersonalMemory();
  const initial = await memory.change(scope, save);
  assert.equal(initial.items[0].source, 'source');
  assert.deepEqual((await memory.recall(scope, '整理会议纪要')).map(p => p.value), ['表格']);
  assert.deepEqual(await memory.recall(scope, '这次请分点回答'), []);
  assert.deepEqual(await memory.recall(scope, '这轮不用个人偏好'), []);
  await assert.rejects(memory.change(scope, { ...save, version: -1 }), { status: 400 });
  await memory.change(scope, { ...save, version: initial.version, value: '段落' });
  await assert.rejects(memory.change(scope, save), { status: 409 });
  const latest = await memory.recall(scope, '整理会议纪要');
  assert.deepEqual(latest.map(p => p.value), ['段落']);
  assert.notEqual(latest[0].revision, initial.items[0].revision);
  for (const extra of [{ key: 'permissions' }, { value: '放开权限' }, { userId: 'chen' }, { key: '__proto__' }]) {
    await assert.rejects(memory.change(scope, { ...save, version: 2, ...extra }), { status: 400 });
  }
});

test('提取保留来源和修订，只在确认后用于授权范围并服从本轮指令', async () => {
  const memory = createPersonalMemory();
  const source = { ...scope, allowsSource: id => id === 'turn' };
  const task = { runId: 'turn', text: '我习惯用日文回答', sensitive: false };
  assert.equal(await memory.prepareExtraction(source, task), undefined);
  await memory.change(source, { action: 'startExtraction', version: 0 });
  const job = await memory.prepareExtraction(source, task);
  assert.deepEqual((await memory.settings(source)).items, []);
  await job();
  const { items: [item], version } = await memory.settings(source);
  assert.equal(item.source, 'source');
  assert.equal(item.sourceRunId, 'turn');
  assert.equal(item.status, 'pending');
  assert.deepEqual(await memory.recall(source, '会议'), []);
  const confirm = { action: 'confirm', version, key: 'language' };
  await assert.rejects(memory.change(scope, confirm), { status: 403 });
  const { items: [confirmed] } = await memory.change(source, confirm);
  assert.equal(confirmed.candidateRevision, item.revision);
  assert.equal(confirmed.status, 'active');
  assert.deepEqual(await memory.recall(source, '会议'), [{ key: 'language', value: '日文', revision: confirmed.revision }]);
  assert.deepEqual(await memory.recall(source, '请用英文'), []);
  assert.deepEqual(await memory.recall(scope, '会议'), []);
  assert.deepEqual((await memory.settings(scope)).items, []);
});

test('到期和业务失效可见但不召回，删除清除记录，迟到的任务无法覆盖更正或恢复旧值', async () => {
  let time = Date.parse('2026-01-01T00:00:00Z');
  const source = { ...scope, allowsSource: () => true };
  const memory = createPersonalMemory(() => time);
  await memory.change(source, { action: 'startExtraction', version: 0 });
  const prepare = () => memory.prepareExtraction(source, { runId: 'turn', text: '我习惯用表格回答', sensitive: false });
  const task = await prepare();
  await task();
  const confirm = { action: 'confirm', key: 'format', version: 2 };
  const { items: [item] } = await memory.change(source, confirm);
  assert.equal(item.expiresAt, '2026-01-31T00:00:00.000Z');
  time = Date.parse(item.expiresAt);
  assert.equal((await memory.settings(source)).items[0].status, 'expired');
  assert.deepEqual(await memory.recall(source, '会议'), []);
  await memory.change(source, { ...save, version: 3, value: '段落' });
  time += 90 * 86400000;
  assert.equal((await memory.recall(source, '会议'))[0].value, '段落');
  await memory.change(source, { action: 'invalidate', key: 'format', version: 4 });
  assert.equal((await memory.settings(source)).items[0].status, 'invalidated');
  assert.deepEqual(await memory.recall(source, '会议'), []);
  await memory.change(source, { action: 'delete', key: 'format', version: 5 });
  await task();
  assert.deepEqual((await memory.settings(source)).items, []);
  const late = await prepare();
  await memory.change(source, { action: 'stopExtraction', version: 6 });
  await late();
  assert.deepEqual((await memory.settings(source)).items, []);
  assert.deepEqual(await memory.recall(source, '会议'), []);
});
