import test from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { openFileLaunches } from '@nexus/assistant-core';

const db = process.env.FILE_JOBS_TEST_URL;
const config = { tenant: 'factory', assistantId: 'manual' };
const actor = randomUUID();
const version = { fileId: randomUUID(), versionId: randomUUID() };
function claim(start, length) {
  return { ...version, start, visible: 3000, mapping: 'txt-v1', text: '甲'.repeat(length) };
}

test('同版已交付 280 个位置，再交付 50 个且重叠 30 个。回放不重复扣减，不能再取新位置',
  { skip: !db }, async t => {
    const store = openFileLaunches(db, config);
    t.after(store.close);
    await store.migrate();
    const deliver = async (...parts) => {
      const reservation = await store.reserve(actor, [parts]);
      await reservation.finish('sent');
      return reservation.allowed;
    };
    assert.deepEqual(await deliver(claim(0, 80), claim(80, 80), claim(160, 40)), [true]);
    assert.deepEqual(await deliver(claim(200, 80)), [true]);
    assert.deepEqual(await deliver(claim(250, 50)), [true]);
    assert.deepEqual(await deliver(claim(0, 80), claim(250, 50)), [true]);
    assert.deepEqual(await deliver(claim(300, 1)), [false]);
  });

test('并发预占，确定未交付才释放，结果不明与旧位置无法映射时停止新增', { skip: !db }, async t => {
  const one = openFileLaunches(db, config);
  const two = openFileLaunches(db, config);
  t.after(one.close);
  t.after(two.close);
  await one.migrate();
  const user = randomUUID();
  const submit = (store, start) => store.reserve(user, [[claim(start, 80)]]);
  await (await one.reserve(user, [[claim(0, 80), claim(80, 80)], [claim(160, 60)]])).finish('sent');
  const concurrent = await Promise.all([submit(one, 220), submit(two, 300)]);
  assert.equal(concurrent.filter(r => r.allowed[0]).length, 1);
  const winner = concurrent.find(r => r.allowed[0]);
  await winner.finish('unsent');
  const start = winner === concurrent[0] ? 300 : 220;
  const retried = await submit(two, start);
  assert.deepEqual(retried.allowed, [true]);
  await winner.finish('sent');
  assert.deepEqual((await submit(one, start + 80)).allowed, [false]);
  await retried.finish('sent');
  assert.deepEqual((await submit(one, start)).allowed, [true]);
  assert.deepEqual((await submit(one, start + 80)).allowed, [false]);
  assert.deepEqual((await one.reserve(user, [[{ ...claim(0, 1), mapping: 'unknown' }]])).allowed, [false]);
  const pendingUser = randomUUID();
  await one.reserve(pendingUser, [[claim(0, 1)]]);
  await one.close();
  assert.deepEqual((await two.reserve(pendingUser, [[claim(1, 1)]])).allowed, [false]);
});

test('仅对即将交付的本人原始证据预占，未发送候选不消耗额度', { skip: !db }, async t => {
  const { EvidenceBook, verifyFileAnswer, textPosition } = await import('@nexus/assistant-core');
  const store = openFileLaunches(db, config);
  t.after(store.close);
  await store.migrate();
  const user = randomUUID();
  const issued = await store.issue(user, { requestId: randomUUID(), assistantId: 'manual', items: [version] });
  const view = await store.redeem(user, issued.launchId, false, async item =>
    ({ ...item, fileName: 'text', type: 'text/plain', version: 1 }));
  const lines = ['E002 上限为 85℃。', 'E001 上限为 75℃。', '甲'.repeat(104)];
  async function submit(line) {
    let id;
    const result = await store.answer(user, view.conversationId, {
      text: '上限', requestId: randomUUID(), intent: 'ask', scope: { mode: 'selectedOnly', files: [version] },
    }, async runId => {
      const book = new EvidenceBook(runId, [version]);
      const excerpt = lines[line - 1];
      id = book.register(randomUUID(), { ...version, line, excerpt, title: 'text', parser: 'txt',
        blockId: 'l' + line, parseId: 'parse', position: textPosition(lines, line, excerpt) }).evidenceId;
      return verifyFileAnswer(book, JSON.stringify([{ kind: 'fact', text: excerpt, evidenceIds: [id] }]));
    });
    return { runId: result.runId, evidenceIds: [id] };
  }
  const a = await submit(1);
  const b = await submit(2);
  assert.equal((await store.excerpts(randomUUID(), [a])).quotes.size, 0);
  assert.equal((await store.excerpts(user, [{...b, evidenceIds:a.evidenceIds}])).quotes.size, 0);
  const delivery = await store.excerpts(user, [b]);
  assert.equal(delivery.quotes.get(b.evidenceIds[0]), lines[1]);
  const { snapshot } = await store.run(user, b.runId);
  snapshot.segments.push({ kind: 'inference', text: '数值不同。', evidenceIds: [b.evidenceIds[0]] });
  delivery.annotate(snapshot.segments);
  assert.equal(snapshot.segments[1].text, '数值不同。');
  assert.equal(snapshot.segments[0].text, 'E001 的温度上限是 75℃。原文「E001 上限为 75℃。」');
  await delivery.finish('sent');
  const replay = await store.excerpts(user, [a,b]);
  const limited = await store.run(user, a.runId);
  replay.annotate(limited.snapshot.segments);
  assert.equal(limited.snapshot.segments[0].text, 'E002 的温度上限是 85℃。');
  assert.equal(replay.quotes.size, 1);
  assert.equal(replay.quotes.get(b.evidenceIds[0]), lines[1]);
});
