import test from 'node:test';
import assert from 'node:assert/strict';
import { personalChat } from '@nexus/assistant-core';

test('创建操作按主体隔离，同参返回原会话，异参冲突', () => {
  const chat = personalChat();
  const alice = { sub: 'alice', permissions: ['Assistant.Access'] };
  const body = { requestId: 'one', assistantId: 'general' };
  const first = chat.create(alice, body);
  assert.deepEqual(chat.create(alice, { ...body, temporary: false }), first);
  assert.notDeepEqual(chat.create({ ...alice, sub: 'another' }, body), first);
  assert.throws(() => chat.create(alice, { ...body, temporary: true }), { status: 409 });
});
