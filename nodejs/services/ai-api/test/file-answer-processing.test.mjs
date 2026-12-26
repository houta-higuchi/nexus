import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import test from 'node:test';
import { fileAnswerResource } from '@nexus/ai-api';
import { createRetrievalIndex, migrateRetrieval, openFileProcessing, parseText, textParser } from '@nexus/knowledge-core';
import postgres from 'postgres';

const db = process.env.FILE_WAIT_VECTOR_TEST_URL;

test('按需处理只在受信范围内复用，企业索引及全局检索没有增加候选', { skip: !db }, async t => {
  const tenant = randomUUID(), peer = randomUUID(), actor = randomUUID();
  const file = { fileId: randomUUID(), versionId: randomUUID() };
  const other = { fileId: randomUUID(), versionId: randomUUID() };
  const processing = openFileProcessing(db, textParser);
  const sql = postgres(db, { onnotice() {} });
  const store = { query: async (query, params) => ({ rows: await sql.unsafe(query, params) }) };
  t.after(async () => { await sql.end(); await processing.close(); });
  await processing.migrate();
  await migrateRetrieval(store);
  const index = createRetrievalIndex(store, { tenantId: tenant, generation: 'one', indexSpace: 'global', dimensions: 2 });
  const embedding = { invoke: async () => [1, 0] };
  await index.add(parseText({ ...other, title: '其他' }, 'E001 上限为 65℃。'), ['1'], embedding);
  const search = async () => (await index.search({ text: 'E001', versions: () => [file, other], embedding })).hits
    .map(x => x.versionId);
  assert.deepEqual(await search(), [other.versionId]);
  const read = async () => ({ ...file, title: '手册', type: 'text/plain', bytes: Buffer.from('E001 上限为 75℃。') });
  const scope = () => 'approved';
  const own = fileAnswerResource(tenant, actor, file, scope);
  const signal = AbortSignal.timeout(10000);
  assert.equal((await processing.process(own, read, signal)).status, 'ready');
  const shared = fileAnswerResource(tenant, peer, file, scope);
  assert.equal((await processing.process(shared, () => assert.fail('不能重复读原文'), signal)).status, 'ready');
  assert.equal((await processing.get(shared)).lines[0], 'E001 上限为 75℃。');
  for (const denied of [fileAnswerResource('other', actor, file, scope),
    fileAnswerResource(tenant, actor, file, () => 'private'), fileAnswerResource(tenant, actor, file)])
    assert.equal(await processing.get(denied), undefined);
  await processing.process(fileAnswerResource(tenant, actor, file), read, signal);
  assert.equal(await processing.get(fileAnswerResource(tenant, peer, file)), undefined);
  assert.deepEqual(await search(), [other.versionId]);
});
