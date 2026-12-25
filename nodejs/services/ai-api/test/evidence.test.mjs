import assert from 'node:assert/strict';
import test from 'node:test';
import { createAssistantApp } from '@nexus/ai-api';

const file = { fileId: 'sample-manual', versionId: 'v3' };

async function chat(t, send) {
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }), send,
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl();
  const api = (path, body, sub = 'alice') => fetch(url + '/api/ai/' + path, {
    method: body ? 'POST' : 'GET',
    headers: { authorization: 'Bearer ' + sub, ...body && { 'content-type': 'application/json' } },
    body: JSON.stringify(body),
  });
  const { conversationId } = await (await api('conversations', { requestId: 'create', assistantId: 'general' })).json();
  const conversation = 'conversations/' + conversationId;
  async function ask(text, parentMessageId) {
    const response = await api(conversation + '/messages', {
      requestId: crypto.randomUUID(), intent: 'ask', text, parentMessageId,
      scope: { mode: 'selectedOnly', files: [file] },
    });
    assert.equal(response.status, 202);
    const path = 'runs/' + (await response.json()).runId;
    const stream = await (await api(path + '/events')).text();
    const frames = [...stream.matchAll(/^data: (.*)$/gm)].map(m => JSON.parse(m[1]));
    const snapshot = await (await api(path)).json();
    assert.equal(snapshot.state, 'Completed');
    assert.equal(frames.length, Number(snapshot.sequence));
    assert.deepEqual(frames.flatMap(f => f.segment ?? []), snapshot.segments);
    const history = await (await api(conversation)).json();
    assert.deepEqual(history.turns.at(-1).segments, snapshot.segments);
    return { path, stream, snapshot, history };
  }
  return { ask, api };
}

test('选定文本由 Pi 读取，E001 引用复用编号，原版本源行仅对该会话用户和执行开放', async t => {
  const { ask, api } = await chat(t);
  const { path, snapshot, stream } = await ask('E001 上限是多少？');
  assert.doesNotMatch(stream, /E002|85℃/);
  const [fact, inference] = snapshot.segments;
  assert.equal(fact.kind, 'fact');
  assert.equal(fact.text, 'E001 上限为 75℃。');
  const [id] = fact.evidenceIds;
  assert.ok(id);
  assert.deepEqual(fact.citations, [{ evidenceId: id, number: 1 }]);
  assert.equal(inference.kind, 'inference');
  assert.deepEqual(inference.citations, fact.citations);
  const target = path + '/evidence/' + id;
  const evidence = await (await api(target)).json();
  assert.deepEqual(evidence.source, file);
  assert.equal(evidence.excerpt, fact.text);
  assert.deepEqual(evidence.locator, { kind: 'lines', label: '第 3 行', line: 3 });
  assert.equal((await api(target, undefined, 'bob')).status, 404);
  const next = await ask('E001 的事故原因是什么？', snapshot.outputMessageId);
  assert.equal((await api(next.path + '/evidence/' + id)).status, 404);
  assert.equal(next.snapshot.segments[0].kind, 'gap');
  assert.match(next.stream, /证据不足.*现场记录/);
  assert.doesNotMatch(next.stream, /75℃/);
});

test('实发全部 SSE 帧、快照和历史均拦截错值、未知与跨 Run 标识及链接，不开放未采纳的依据', async t => {
  const ids = [];
  const { ask, api } = await chat(t, async ({ parts }) => {
    const last = parts.at(-1);
    if (last.kind === 'user') return [{ name: 'readAlarmLimit', args: {}, id: 'read' }];
    const { evidenceId, excerpt } = JSON.parse(JSON.parse(last.content).text);
    assert.equal(excerpt, 'E001 上限为 75℃。');
    ids.push(evidenceId);
    const fact = { kind: 'fact', text: excerpt, evidenceIds: [evidenceId] };
    if (ids.length === 1) return JSON.stringify([fact]);
    return JSON.stringify([
      { ...fact, text: 'E001 上限为 85℃。' },
      { ...fact, evidenceIds: ['ev_unknown'] },
      { ...fact, evidenceIds: [ids[0]] },
      { ...fact, url: 'https://example.invalid/proof' },
      { ...fact, text: '[核验](https://example.invalid/proof)' },
    ]);
  });
  const first = await ask('E001 上限');
  assert.equal(first.snapshot.segments[0].kind, 'fact');
  const { path, stream, snapshot, history } = await ask('E001 上限', first.snapshot.outputMessageId);
  assert.equal(ids.length, 2);
  assert.notEqual(ids[0], ids[1]);
  assert.doesNotMatch(JSON.stringify({ stream, snapshot, history }), /85℃|ev_unknown|example.invalid/);
  assert.doesNotMatch(stream, /75℃|ev_/);
  assert.match(stream, /未通过核验/);
  assert.ok(snapshot.segments.every(s => s.kind === 'gap' && s.evidenceIds.length === 0));
  for (const id of ids) assert.equal((await api(path + '/evidence/' + id)).status, 404);
});
