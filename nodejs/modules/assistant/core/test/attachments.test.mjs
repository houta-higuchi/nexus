import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID as uuid } from 'node:crypto';
import { openAttachments } from '@nexus/assistant-core';

const database = process.env.PRIVATE_ATTACHMENT_DB;

test('同一主体重试绑定同版，另一主体不可复用，到期先拒绝再补扫', { skip: !database }, async t => {
  let now = Date.now();
  const store = openAttachments(database, () => now);
  t.after(() => store.close());
  await store.migrate();
  const actor = uuid(), requestId = uuid(), other = uuid();
  const file = { fileId: uuid(), versionId: uuid(), version: 1, fileName: '2.txt', expiresAt: now + 86400000 };
  const id = await store.bind(actor, requestId, file, Buffer.from('测试'));
  assert.equal(await store.bind(actor, requestId, file, Buffer.from('测试')), id);
  await assert.rejects(store.bind(actor, requestId, { ...file, expiresAt: file.expiresAt + 500 }, Buffer.from('测试')));
  await assert.rejects(store.selection(other, id));
  await assert.rejects(store.reuse(other, id, uuid()));
  const copy = uuid(), next = await store.reuse(actor, id, copy);
  assert.notEqual(next, id);
  assert.equal(await store.reuse(actor, id, copy), next);
  now = file.expiresAt - 1;
  assert.deepEqual(await store.selection(actor, next), file);
  now++;
  await assert.rejects(store.selection(actor, id));
  await assert.rejects(store.reuse(actor, next, uuid()));
  assert.ok(await store.purge() >= 1);
  assert.equal(await store.purge(), 0);
  now--;
  await assert.rejects(store.selection(actor, next));
  await assert.rejects(store.bind(actor, requestId, file, Buffer.from('测试')));
});

test('同一问题只提交一次，租约有效时仅确认本次调用，取消后禁止回写', { skip: !database }, async t => {
  const store = openAttachments(database);
  t.after(() => store.close());
  await store.migrate();
  const actor = uuid(), requestId = uuid(), other = uuid();
  const file = { fileId: uuid(), versionId: uuid(), version: 1, fileName: '2.txt', expiresAt: Date.now() + 86400000 };
  const chat = await store.bind(actor, uuid(), file, Buffer.from('测试'));
  const ask = text => store.ask(actor, chat, requestId, text, async taskId => ({ taskId, actor, proof: uuid() }));
  const run = await ask('E001');
  assert.equal(run, await ask('E001'));
  await assert.rejects(ask('E002'));
  assert.deepEqual(Array.from(await store.history(actor, chat)), [{ runId: run, text: 'E001' }]);
  await assert.rejects(store.runFile(other, run));
  assert.ok((await store.pending()).some(x => x.taskId === run));
  const lease = await store.claim(run);
  assert.equal(await store.claim(run), undefined);
  const call = { taskId: run, fileId: file.fileId, versionId: file.versionId, callId: uuid(), purpose: 'qa' };
  const expected = {
    actorId: actor, clientId: 'worker', target: {
      application: 'File', api: 'FileAttachment.Check',
      operation: 'FileAttachment.Check', revision: '1'
    }, call
  };
  await lease.register('Check', 'worker', '1', call.callId);
  assert.equal(await store.verify(run, expected), true);
  assert.equal(await store.verify(run, { ...expected, call: { ...call, versionId: uuid() } }), false);
  await assert.rejects(store.cancel(other, run, uuid()));
  assert.equal(await store.cancel(actor, run, uuid()), 'cancelled');
  assert.equal(await store.verify(run, expected), false);
  await assert.rejects(lease.finish({ segments: [], sources: [] }));
  assert.equal((await store.result(actor, run)).body.status, 'cancelled');
});

test('恢复只接受当前租约，已核实事实交付受计量控制的原句和行号', { skip: !database }, async t => {
  const { EvidenceBook, verifyFileAnswer, textPosition } = await import('@nexus/assistant-core');
  let now = Date.now();
  const store = openAttachments(database, () => now);
  t.after(() => store.close());
  await store.migrate();
  const actor = uuid(), version = { fileId: uuid(), versionId: uuid() };
  const chat = await store.bind(actor, uuid(), { ...version, version: 1, fileName: 'e.txt', expiresAt: now + 86400000 }, Buffer.from('测试'));
  const run = await store.ask(actor, chat, uuid(), 'E001', async taskId => ({ taskId, actor, proof: uuid() }));
  const old = await store.claim(run);
  now += 60001;
  const lease = await store.claim(run);
  await assert.rejects(old.finish());
  const book = new EvidenceBook(run, [version]);
  const excerpt = 'E001 上限为 75℃。';
  const { evidenceId } = book.register(uuid(), {
    ...version, parser: 'text-lines-v1', parseId: 'txt', title: 'e.txt',
    blockId: 'line-2', line: 2, excerpt, position: textPosition(['头'.repeat(200), excerpt], 2, excerpt)
  });
  await lease.finish(verifyFileAnswer(book, JSON.stringify([{ kind: 'fact', text: excerpt, evidenceIds: [evidenceId] }])));
  const { body, finish } = await store.result(actor, run, true);
  assert.match(body.answer, /75℃/);
  assert.deepEqual(body.evidence, [{ evidenceId, first: 2, last: 2, excerpt }]);
  assert.equal((await store.result(actor, run, true)).body.evidence[0].excerpt, undefined);
  await finish('sent');
  assert.equal((await store.result(actor, run, false)).body.evidence[0].excerpt, undefined);
  assert.deepEqual(await store.citation(actor, run, evidenceId), { first: 2, last: 2, excerpt });
  await assert.rejects(store.citation(actor, run, 'ev_' + uuid()));
});

test('写回答案等待 PostgreSQL 行锁期间到期，补扫之前也没有持久化结果', { skip: !database }, async t => {
  let now = Date.now();
  const store = openAttachments(database, () => now);
  const { default: postgres } = await import('postgres');
  const lock = postgres(database, { max: 1 });
  t.after(() => Promise.all([store.close(), lock.end()]));
  await store.migrate();
  const actor = uuid(), file = { fileId: uuid(), versionId: uuid(), version: 1, fileName: 'a.txt', expiresAt: now + 1000 };
  const chat = await store.bind(actor, uuid(), file, Buffer.from('测试'));
  const run = await store.ask(actor, chat, uuid(), 'E001', async taskId => ({ taskId, actor, proof: uuid() }));
  const lease = await store.claim(run);
  let write;
  await lock.begin(async tx => {
    await tx`SELECT run FROM assistant.private_runs WHERE run=${run} FOR UPDATE`;
    write = assert.rejects(lease.finish({ segments: [], sources: [] }));
    const until = Date.now() + 5000;
    while (true) {
      const blocked = await tx`SELECT 1 FROM pg_stat_activity WHERE pg_backend_pid()=ANY(pg_blocking_pids(pid))`;
      if (blocked.count) break;
      assert.ok(Date.now() < until, '写回应等待行锁');
      await new Promise(resolve => setTimeout(resolve, 10));
    }
    now = file.expiresAt;
  });
  await write;
  now--;
  assert.deepEqual((await store.result(actor, run)).body, { status: 'waiting' });
});
