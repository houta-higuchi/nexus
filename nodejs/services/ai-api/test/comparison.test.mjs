import test, { before, after } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { createAssistantApp } from '@nexus/ai-api';
import { comparisonDemo } from './comparison-demo.mjs';

let demo;
before(async () => { demo = await comparisonDemo(); });
after(async () => demo?.close());

async function ask(t, text, knowledgeBaseIds, options = {}) {
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    ...demo.options, ...options,
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => { demo.blocked.clear(); return app.close(); });
  const base = await app.getUrl() + '/api/ai/';
  const request = (path, body) => fetch(base + path, {
    method: body ? 'POST' : 'GET',
    headers: { authorization: 'Bearer lin', 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
  const created = await request('conversations', { requestId: randomUUID(), assistantId: 'general' });
  const conversation = 'conversations/' + (await created.json()).conversationId;
  const submitted = await request(conversation + '/messages', {
    requestId: randomUUID(), intent: 'ask', text, scope: { mode: 'knowledgeBases', knowledgeBaseIds },
  });
  assert.equal(submitted.status, 202);
  const path = 'runs/' + (await submitted.json()).runId;
  const events = await (await request(path + '/events')).text();
  const snapshot = await (await request(path)).json();
  assert.equal(snapshot.state, 'Completed');
  return {
    request, conversation, snapshot,
    derive: intent => request(conversation + '/messages', {
      requestId: randomUUID(), intent, parentMessageId: snapshot.outputMessageId,
    }),
    events, segments: snapshot.segments, history: () => request(conversation),
    evidence: id => request(path + '/evidence/' + id),
  };
}

test('按授权知识库并列两版手册，显示各自适用条件和冲突，撤销旧版后拒绝交付整个比较', async t => {
  const { events, segments, history, evidence } = await ask(t, '比较两版手册的 E001 上限', ['previous', 'current']);
  assert.match(events, /无法确认哪一版更权威/);
  assert.deepEqual(segments.slice(0, 2).map(s => s.text), [
    'v2 · E001 适用于旧机组，上限为 70℃。', 'v3 · E001 适用于新机组，上限为 75℃。',
  ]);
  const conflict = segments[2];
  assert.equal(conflict.kind, 'inference');
  assert.deepEqual(conflict.citations, [...segments[0].citations, ...segments[1].citations]);
  const [older, newer] = conflict.evidenceIds;
  for (const [id, versionId, line] of [[older, 'v2', 2], [newer, 'v3', 3]]) {
    const result = await (await evidence(id)).json();
    assert.deepEqual(result.source, { fileId: 'comparison-manual', versionId });
    assert.equal(result.locator.line, line);
  }
  demo.blocked.add('v2');
  assert.equal((await evidence(older)).status, 403);
  assert.equal((await history()).status, 403);
});

test('合成上报与手册分别核验，受限推断必须同时引用二者，设备失权后隐藏答案', async t => {
  const { events, segments, history, evidence } = await ask(t, '核对 E001 故障上报与手册', ['current']);
  assert.match(events, /76℃/);
  assert.doesNotMatch(events, /旧机组/);
  const [manual, measurement, inference] = segments;
  assert.match(manual.text, /新机组.*75℃/);
  assert.match(measurement.text, /2026-01-02T00:00:00Z 76℃[\s\S]*缺失 2 条/);
  assert.match(inference.text, /可能.*仍需现场核实/);
  assert.deepEqual(inference.citations, [...manual.citations, ...measurement.citations]);
  const [fileId, measureId] = inference.evidenceIds;
  const file = await (await evidence(fileId)).json();
  assert.equal(file.locator.line, 3);
  assert.equal(file.source.versionId, 'v3');
  const readings = await (await evidence(measureId)).json();
  assert.deepEqual(readings.source, { deviceId: 'E001' });
  assert.equal(readings.locator.kind, 'measurements');
  assert.equal(readings.locator.from, '2026-01-01T00:00:00Z');
  assert.equal(readings.locator.to, '2026-01-06T00:00:00Z');
  assert.equal(readings.excerpt, measurement.text);
  demo.blocked.add('E001');
  assert.equal((await evidence(measureId)).status, 403);
  assert.equal((await history()).status, 403);
});

test('同一问题涉及两版手册和上报时，保留冲突，分别标注各版推断依据', async t => {
  const { segments } = await ask(t, '对照两版手册核对 E001 实测上报', ['previous', 'current']);
  const [older, newer, conflict, readings, first, second] = segments;
  assert.match(conflict.text, /无法确认/);
  assert.match(readings.text, /76℃/);
  for (const [manual, inference] of [[older, first], [newer, second]]) {
    assert.match(inference.text, /仍需现场核实/);
    assert.deepEqual(inference.citations, [...manual.citations, ...readings.citations]);
  }
});

test('复用设备上报和条款不再检索，重新分析重新取数，撤权后两份引用与重生成均拒绝', async t => {
  let embeddings = 0;
  const { request, derive, snapshot } = await ask(t, '核对 E001 故障上报与手册', ['current'], {
    retrieval() {
      const { index, embedding } = demo.options.retrieval();
      return { index, embedding: { ...embedding, send(...args) { embeddings++; return embedding.send(...args); } } };
    },
  });
  const runs = [snapshot];
  for (const intent of ['regenerate', 'reanalyze']) {
    const response = await derive(intent);
    assert.equal(response.status, 202);
    const path = 'runs/' + (await response.json()).runId;
    const stream = await (await request(path + '/events')).text();
    assert.equal(embeddings, intent === 'regenerate' ? 1 : 2);
    assert.match(stream, /75℃/);
    assert.match(stream, /76℃/);
    const current = await (await request(path)).json();
    assert.equal(current.state, 'Completed');
    const ids = current.segments.flatMap(s => s.evidenceIds);
    assert.equal(new Set(ids).size, 2);
    assert.ok(!runs.some(run => run.segments.some(s => s.evidenceIds.some(id => ids.includes(id)))));
    runs.push(current);
  }
  demo.blocked.add('E001');
  assert.equal((await derive('regenerate')).status, 403);
  for (const run of runs) {
    const path = 'runs/' + run.runId;
    assert.equal((await request(path + '/events')).status, 403);
    assert.equal((await request(path + '/evidence/' + run.segments[0].evidenceIds[0])).status, 403);
  }
});
