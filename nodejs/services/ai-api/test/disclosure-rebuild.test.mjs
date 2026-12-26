import test from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import postgres from 'postgres';
import { openFileProcessing, textParser, migrateRetrieval, createIndexRotation } from '@nexus/knowledge-core';
import { openFileLaunches, EvidenceBook, textPosition, verifyFileAnswer } from '@nexus/assistant-core';

const { ASSISTANT_TEST_DB, NEXUS_R2_TEST_URL } = process.env;
test('问答分支复用位置，重解析和独立索引重建不重置额度，无法对应旧位置时不发原文', {
  skip: !ASSISTANT_TEST_DB || !NEXUS_R2_TEST_URL,
}, async t => {
  const tenant = randomUUID(), actor = randomUUID(), assistantId = 'manual';
  const item = { fileId: randomUUID(), versionId: randomUUID() };
  const store = openFileLaunches(ASSISTANT_TEST_DB, { tenant, assistantId });
  const processing = openFileProcessing(NEXUS_R2_TEST_URL, textParser);
  const sql = postgres(NEXUS_R2_TEST_URL, { onnotice() {} });
  const db = { query: async (text, params = []) => ({ rows: await sql.unsafe(text, params) }) };
  t.after(async () => { await store.close(); await processing.close(); await sql.end(); });
  await store.migrate();
  await processing.migrate();
  await db.query('CREATE EXTENSION IF NOT EXISTS vector');
  await migrateRetrieval(db);
  const job = { ...item, share: tenant };
  const lines = ['E001 上限为 75℃。', 'E002 上限为 85℃。', '甲'.repeat(104)];
  const launch = await store.issue(actor, { requestId: randomUUID(), assistantId, items: [item] });
  const metadata = async version => ({ ...version, fileName: 'text', version: 3, type: 'text/plain' });
  const { conversationId } = await store.redeem(actor, launch.launchId, true, metadata);
  const rotation = createIndexRotation(db, {
    tenantId: tenant, baseId: 'test',
    snapshot: () => ({ revision: 1, permissionRevision: 1, versions: [item] }),
    read: async () => ({ document: await processing.get(job), sections: ['limits','limits','notes'] }),
    validate: async compare => (await compare('E001')).vector[0]?.fileId === item.fileId,
  });
  async function rebuild(generation, newline) {
    await processing.forget(job);
    const result = await processing.process(job, async () => ({
      ...item, type: 'text/plain', title: 'manual', bytes: Buffer.from(lines.join(newline)),
    }), AbortSignal.timeout(5000));
    assert.equal(result.status, 'ready');
    await rotation.refresh({ generation, indexSpace: 'local', dimensions: 2 }, { invoke: async () => [1, 1] });
    await rotation.activate(generation);
    return result.text;
  }
  async function answer(index, editMessageId) {
    const doc = await processing.get(job);
    let evidence;
    const turn = await store.answer(actor, conversationId, {
      text: '上限', intent: 'ask', requestId: randomUUID(), scope: { mode: 'selectedOnly', files: [item] }, editMessageId,
    }, async run => {
      assert.equal(await store.remove(actor, conversationId, metadata), 'busy');
      const book = new EvidenceBook(run, [item]);
      const excerpt = doc.lines[index];
      evidence = book.register(randomUUID(), { ...item, line: index + 1, excerpt, title: doc.title, parser: doc.parser,
        blockId: 'l' + index, parseId: doc.parseId, position: textPosition(doc.lines, index + 1, excerpt) }).evidenceId;
      return verifyFileAnswer(book, JSON.stringify([{ kind: 'fact', text: excerpt, evidenceIds: [evidence] }]));
    });
    const delivery = await store.excerpts(actor, [{ runId: turn.runId, evidenceIds: [evidence] }]);
    await delivery.finish('sent');
    return { ...turn, quote: delivery.quotes.get(evidence) };
  }
  const first = await rebuild('one', '\r\n');
  const original = await answer(0);
  assert.equal(original.quote, lines[0]);
  assert.notEqual(await rebuild('two', '\n'), first);
  assert.equal((await answer(0, original.inputMessageId)).quote, lines[0]);
  assert.equal((await answer(1, original.inputMessageId)).quote, undefined);
  lines.reverse();
  await rebuild('three', '\n');
  assert.equal((await answer(2)).quote, undefined);
  assert.equal(await store.remove(actor, conversationId, metadata), true);
  assert.equal(await store.run(actor, original.runId), undefined);
});
