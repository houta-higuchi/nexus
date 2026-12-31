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

test('派生请求限定同会话原回答，拒绝附带范围、替换问题、跨会话与未授权来源', async () => {
  const owner = { sub: 'alice', permissions: ['Assistant.Access'] };
  let granted = true;
  const chat = personalChat(async ({ evidence }, emit) => {
    const { evidenceId, excerpt } = evidence.register('read', {
      fileId: 'manual', versionId: 'v3', title: '合成手册', parser: 'text',
      parseId: 'parse', blockId: 'line1', line: 1, excerpt: 'E001 上限为 75℃。',
    });
    emit(evidence.verify(JSON.stringify([{ kind: 'fact', text: excerpt, evidenceIds: [evidenceId] }]))[0]);
  }, undefined, undefined, {
    list: () => [], resolve: () => granted ? [{ fileId: 'manual', versionId: 'v3' }] : [],
  });
  const create = requestId => chat.create(owner, { requestId, assistantId: 'general' }).conversationId;
  const id = create('a');
  const other = create('b');
  const scope = { mode: 'knowledgeBases', knowledgeBaseIds: ['manuals'] };
  const ref = chat.submit(owner, id, { requestId: 'ask', intent: 'ask', text: '提问', model: 'fast', scope });
  await new Promise(resolve => setImmediate(resolve));
  const parentMessageId = chat.snapshot(owner, ref.runId).outputMessageId;
  for (const intent of ['regenerate', 'reanalyze']) {
    const body = { intent, requestId: intent, parentMessageId };
    for (const extra of [{ scope }, { text: '替换' }, { editMessageId: ref.inputMessageId },
      { evidenceIds: ['other'] }, { parentMessageId: undefined }]) {
      assert.throws(() => chat.submit(owner, id, { ...body, ...extra }), { status: 400 });
    }
    assert.throws(() => chat.submit(owner, other, body), { status: 409 });
    assert.throws(() => chat.submit(owner, id, { ...body, parentMessageId: ref.inputMessageId }), { status: 409 });
    assert.throws(() => chat.submit({ ...owner, sub: 'bob' }, id, body), { status: 404 });
    granted = false;
    assert.throws(() => chat.submit(owner, id, body), { status: 403 });
    granted = true;
  }
  const body = { intent: 'reanalyze', requestId: 'retry', parentMessageId };
  const next = chat.submit(owner, id, body);
  assert.deepEqual(chat.submit(owner, id, body), next);
  assert.throws(() => chat.submit(owner, id, { ...body, intent: 'regenerate' }), { status: 409 });
  const turns = chat.read(owner, id).turns;
  assert.equal(turns.length, 2);
  assert.equal(turns[1].model, 'fast');
  assert.deepEqual(turns[1].scope, scope);
  assert.equal(turns[1].parentMessageId, undefined);
});
