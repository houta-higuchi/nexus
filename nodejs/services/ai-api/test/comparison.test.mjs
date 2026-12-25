import test, { before, after } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { createAssistantApp } from '@nexus/ai-api';
import { comparisonDemo } from './comparison-demo.mjs';

let demo;
before(async () => { demo = await comparisonDemo('chen'); });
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

test('追问只引用手册时，曾送模型的上报记录撤权也阻断分支回放、搜索与派生', async t => {
  const { request, conversation, snapshot } = await ask(t, '标记甲 E001 实测上报', ['current']);
  const submit = input => request(conversation + '/messages', { requestId: randomUUID(), ...input });
  const child = await submit({
    intent: 'ask', text: '只查 E001 手册', parentMessageId: snapshot.outputMessageId,
    scope: { mode: 'knowledgeBases', knowledgeBaseIds: ['current'] },
  });
  const path = 'runs/' + (await child.json()).runId;
  assert.match(await (await request(path + '/events')).text(), /75℃/);
  const branch = await (await request(path)).json();
  assert.doesNotMatch(JSON.stringify(branch), /76℃/);
  const search = 'conversations?q=' + encodeURIComponent('76℃');
  assert.match(await (await request(search)).text(), /标记甲/);
  const derive = () => submit({ intent: 'regenerate', parentMessageId: branch.outputMessageId });
  const paths = [conversation, path, path + '/events', path + '/evidence/' + branch.segments[0].evidenceIds[0]];
  const sibling = await submit({
    intent: 'ask', editMessageId: snapshot.inputMessageId, text: '新版 E001 手册',
    scope: { mode: 'knowledgeBases', knowledgeBaseIds: ['current'] },
  });
  const independent = 'runs/' + (await sibling.json()).runId;
  assert.match(await (await request(independent + '/events')).text(), /75℃/);
  demo.blocked.add('E001');
  assert.match(await (await request(independent)).text(), /75℃/);
  for (const target of paths) {
    const response = await request(target);
    assert.equal(response.status, 403, target);
    assert.doesNotMatch(await response.text(), /标记甲|76℃|75℃/);
  }
  assert.equal((await derive()).status, 403);
  for (const target of [search, 'conversations']) assert.deepEqual(await (await request(target)).json(), []);
  demo.blocked.clear();
  assert.equal((await request(path)).status, 200);
});

test('一个来源的授权服务故障仅隐藏关联会话，恢复后按当前范围复核', async t => {
  let offline = false;
  const { request, conversation, snapshot } = await ask(t, '标记乙 比较 E001 两版手册', ['previous', 'current'], {
    knowledge: {
      ...demo.options.knowledge,
      resolve(...args) {
        if (offline && args[2].includes('previous')) throw new Error('受限内部信息');
        return demo.options.knowledge.resolve(...args);
      },
    },
  });
  const second = await request('conversations', { requestId: 'other', assistantId: 'general' });
  const { conversationId } = await second.json();
  const sent = await request('conversations/' + conversationId + '/messages', {
    requestId: 'v3', text: 'E001 新版', intent: 'ask',
    scope: { mode: 'knowledgeBases', knowledgeBaseIds: ['current'] },
  });
  assert.match(await (await request('runs/' + (await sent.json()).runId + '/events')).text(), /75℃/);
  const search = 'conversations?q=E001';
  assert.equal((await (await request(search)).json()).length, 2);
  for (const unavailable of [true, false]) {
    offline = unavailable;
    if (!offline) demo.blocked.add('v2');
    const response = await request(search);
    assert.equal(response.status, 200);
    const visible = await response.json();
    assert.deepEqual(visible.map(item => item.conversationId), [conversationId]);
    assert.doesNotMatch(JSON.stringify(visible), /标记乙|70℃|受限内部/);
    for (const path of [conversation, 'runs/' + snapshot.runId + '/events']) {
      const denied = await request(path);
      assert.equal(denied.status, unavailable ? 503 : 403);
      assert.doesNotMatch(await denied.text(), /标记乙|70℃|受限内部/);
    }
  }
  demo.blocked.clear();
  assert.equal((await (await request(search)).json()).length, 2);
});

test('宽用户预热后窄用户只能检索当前版，在重排及推理前撤权均不再外发', async t => {
  const sent = [];
  let revokeAfter;
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    knowledge: demo.options.knowledge,
    retrieval() {
      const { index, embedding } = demo.options.retrieval();
      return {
        index, embedding: { ...embedding, async send(request) {
          sent.push(request);
          if (revokeAfter === 'embedding') demo.blocked.add('v2');
          return embedding.send(request);
        } },
        rerank: {
          ...embedding, routes: [{ purpose: 'rerank', selection: 'auto', deployments: ['rank'] }],
          deployments: [{ ...embedding.deployments[0], id: 'rank', capabilities: ['rerank'] }],
          async send(request) {
            sent.push(request);
            if (revokeAfter === 'rerank') demo.blocked.add('v2');
            return request.parts.slice(1).map((_, i) => i);
          },
        },
      };
    },
    async send(request) {
      sent.push(request);
      const result = request.parts.findLast(part => part.kind === 'result');
      if (!result) return [{ id: 'retrieve', name: 'searchKnowledge', args: {} }];
      const { sources } = JSON.parse(JSON.parse(result.content).text);
      return JSON.stringify(sources.map(({ excerpt, evidenceId }) => ({
        kind: 'fact', text: excerpt, evidenceIds: [evidenceId],
      })));
    },
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => { demo.blocked.clear(); return app.close(); });
  const base = await app.getUrl() + '/api/ai/';
  async function run(sub, stage) {
    demo.blocked.clear();
    revokeAfter = stage;
    sent.length = 0;
    const request = (path, body) => fetch(base + path, {
      method: body ? 'POST' : 'GET', body: JSON.stringify(body),
      headers: { authorization: 'Bearer ' + sub, 'content-type': 'application/json' },
    });
    const response = await request('conversations', { requestId: randomUUID(), assistantId: 'general' });
    const submitted = await request('conversations/' + (await response.json()).conversationId + '/messages', {
      requestId: 'ask', intent: 'ask', text: 'E001 上限',
      scope: { mode: 'knowledgeBases', knowledgeBaseIds: ['previous', 'current'] },
    });
    assert.equal(submitted.status, 202);
    const path = 'runs/' + (await submitted.json()).runId;
    const events = await (await request(path + '/events')).text();
    assert.equal((await request(path)).status, stage ? 403 : 200);
    return events;
  }
  assert.match(await run('lin'), /旧机组/);
  assert.match(JSON.stringify(sent[2]), /旧机组/);
  assert.match(JSON.stringify(sent[3]), /旧机组/);
  const narrow = await run('chen');
  assert.match(narrow, /新机组/);
  assert.doesNotMatch(narrow + JSON.stringify(sent), /旧机组|70℃/);
  for (const stage of ['embedding', 'rerank']) {
    assert.doesNotMatch(await run('lin', stage), /旧机组|70℃/);
    assert.deepEqual(sent.map(item => item.purpose),
      stage === 'embedding' ? ['inference', 'embedding'] : ['inference', 'embedding', 'rerank']);
  }
});

test('停用发布目录中的设备查询后，手册对照只提供手册依据', async t => {
  const { createToolCatalog, deviceQuery } = await import('@nexus/tool-core');
  const { catalogToolChat } = await import('@nexus/ai-api');
  const catalog = createToolCatalog();
  let calls = 0;
  const device = deviceQuery(async () => { calls++; throw Error(); });
  catalog.deploy(device);
  catalog.configure(device.definition, [{ tenantId: 'synthetic', subjectId: 'lin', assistantId: 'general', maxRisk: 1 }]);
  assert.equal(await catalog.release({ sub: 'admin', permissions: ['AiAdmin.Access', 'AiAdmin.Tools.Manage', 'AiAdmin.Tools.Read'] },
    { name: 'device_query', version: '1', action: 'disable', revision: 0 }), 'ok');
  const { segments } = await ask(t, '对照 E001 实测与上限', ['current'], {
    tools: catalogToolChat(catalog, () => ({ tenantId: 'synthetic', maxCalls: 1,
      scope: () => ({ permissions: ['device.read'], resources: ['E001'] }),
    })),
  });
  assert.equal(calls, 0);
  assert.match(JSON.stringify(segments), /新机组/);
  assert.doesNotMatch(JSON.stringify(segments), /实测|76℃/);
});
