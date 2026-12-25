import { randomUUID } from 'node:crypto';
import assert from 'node:assert/strict';
import test from 'node:test';
import * as knowledge from '@nexus/knowledge-core';

const database = process.env.ASSISTANT_TEST_DB;
test('两名等待者竞争同版本的处理租约，重开后复用原文，仅共享同一策略的结果', {
  skip: !database && '需要隔离 PostgreSQL',
}, async t => {
  const file = { fileId: 'manual', versionId: 'v3' };
  const job = { ...file, share: randomUUID() };
  const signal = AbortSignal.timeout(15000);
  let reads = 0;
  let parses = 0;
  const parser = {
    ...knowledge.textParser,
    parse(input, signal) {
      parses++;
      return knowledge.textParser.parse(input, signal);
    },
  };
  const open = () => {
    const tasks = knowledge.openFileProcessing(database, parser);
    t.after(() => tasks.close());
    return tasks;
  };
  const first = open();
  await first.migrate();
  const other = open();
  const read = async () => {
    reads++;
    return { ...file, title: '手册', type: 'text/plain', bytes: Buffer.from('条款\nE001 上限为 75℃。') };
  };
  assert.equal(await first.get(job), undefined);
  await Promise.all([first.process(job, read, signal), other.process(job, read, signal)]);
  const restarted = open();
  assert.equal((await restarted.process(job, read, signal)).status, 'ready');
  const doc = await restarted.get(job);
  assert.equal(doc.lines[1], 'E001 上限为 75℃。');
  assert.equal(reads, 1);
  assert.equal(parses, 1);
  assert.equal(await first.get({ ...job, share: randomUUID() }), undefined);
  assert.equal(await first.get({ ...job, versionId: 'v4' }), undefined);
});

test('未就绪和依赖故障可以重试，错版与格式错误都不能写入结果', {
  skip: !database && '需要隔离 PostgreSQL',
}, async t => {
  const tasks = knowledge.openFileProcessing(database, knowledge.textParser);
  t.after(() => tasks.close());
  await tasks.migrate();
  const job = { fileId: 'manual', versionId: 'v3', share: randomUUID() };
  const file = { fileId: 'manual', versionId: 'v3', title: '手册', type: 'text/plain', bytes: Buffer.from('条款') };
  const process = read => tasks.process(job, read, AbortSignal.timeout(10000));
  assert.equal((await process(async () => undefined)).status, 'pending');
  assert.equal((await process(async () => { throw Error('服务内部故障'); })).status, 'unavailable');
  assert.equal((await process(async () => ({ ...file, versionId: 'v2' }))).status, 'version');
  assert.equal((await process(async () => ({ ...file, fileId: 'other' }))).status, 'version');
  assert.equal(await tasks.get(job), undefined);
  assert.equal((await process(async () => ({ ...file, type: 'application/pdf' }))).status, 'processing');
  assert.equal((await process(async () => file)).status, 'processing');
  assert.equal(await tasks.get(job), undefined);
});

test('清理已过期附件的解析副本，不影响其他范围，迟到的读取也无法写回', {
  skip: !database && '需要隔离 PostgreSQL',
}, async t => {
  const processing = knowledge.openFileProcessing(database, knowledge.textParser);
  t.after(() => processing.close());
  await processing.migrate();
  const file = { fileId: 'private', versionId: 'v1' };
  const job = { ...file, share: randomUUID() };
  const other = { ...file, share: randomUUID() };
  const input = { ...file, title: '合成附件', type: 'text/plain', bytes: Buffer.from('原文') };
  const signal = AbortSignal.timeout(15000);
  for (const selected of [job, other]) {
    assert.equal((await processing.process(selected, async () => input, signal)).status, 'ready');
  }
  await processing.forget(job);
  assert.equal(await processing.get(job), undefined);
  assert.deepEqual((await processing.get(other)).lines, ['原文']);
  await processing.process(job, async () => {
    await processing.forget(job);
    return input;
  }, signal);
  assert.equal(await processing.get(job), undefined);
});
