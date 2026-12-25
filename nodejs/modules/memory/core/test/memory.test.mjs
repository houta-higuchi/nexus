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
