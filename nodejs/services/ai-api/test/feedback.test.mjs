import assert from 'node:assert/strict';
import test from 'node:test';
import { createAdminApp, createAssistantApp, syntheticChatTools } from '@nexus/ai-api';
import { createFeedbackStore } from '@nexus/evaluation-core';
import { createModelLedger, ModelTransientError } from '@nexus/model-core';

async function fixture(t, options = {}) {
  const feedback = createFeedbackStore();
  const ledger = createModelLedger();
  const permissions = ['AiAdmin.Access', 'AiAdmin.Feedback.Read'];
  const assistant = await createAssistantApp({
    feedback, ledger, session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    tools: syntheticChatTools(['alice']), ...options,
  });
  const admin = await createAdminApp({
    feedback, session: async sub => ({ sub, permissions: sub === 'reader' ? permissions : ['AiAdmin.Access'] }),
  });
  for (const app of [assistant, admin]) {
    t.after(() => app.close());
    await app.listen(0, '127.0.0.1');
  }
  const url = await assistant.getUrl();
  const management = await admin.getUrl();
  const get = (id, sub = 'reader') => fetch(management + '/api/ai-admin/feedback/' + id, {
    headers: { authorization: 'Bearer ' + sub },
  });
  const api = (path, body, token = 'alice') => fetch(url + '/api/ai/' + path, {
    method: body ? 'POST' : 'GET',
    headers: { authorization: 'Bearer ' + token, ...body && { 'content-type': 'application/json' } },
    body: JSON.stringify(body),
  });
  async function ask(text, scope = { mode: 'auto' }, token) {
    const { conversationId } = await (await api('conversations',
      { requestId: crypto.randomUUID(), assistantId: 'general' }, token)).json();
    const ref = await (await api('conversations/' + conversationId + '/messages',
      { requestId: 'ask', text, scope, intent: 'ask' }, token)).json();
    const path = 'runs/' + ref.runId;
    const events = await (await api(path + '/events', undefined, token)).text();
    assert.match(events, /event: terminal/);
    const snapshot = await (await api(path, undefined, token)).json();
    assert.equal(snapshot.state, 'Completed');
    return { path, events, conversationId, snapshot };
  }
  return { api, ask, get, ledger, permissions };
}

const body = { requestId: 'report', category: 'factual', correction: '请核实设备编号。' };

test('从已交付回答追到同一执行的两轮三次模型尝试与未获准的实际工具版本', async t => {
  let calls = 0;
  const { ask, api, get, ledger, permissions } = await fixture(t, {
    async send(_request, _signal, call) {
      if (!calls++) throw new ModelTransientError('rate-limit');
      call.report({ inputTokens: 40, outputTokens: 8 });
      if (calls === 2) return [{ id: 'query', name: 'device_query',
        args: { code: 'E002', from: '2026-01-01T00:00:00Z', to: '2026-01-03T00:00:00Z' } }];
      return '不应采纳模型原文';
    },
  });
  const { path, snapshot, conversationId } = await ask('核对 E002');
  const route = path + '/feedback';
  assert.equal((await api(route, body, 'bob')).status, 404);
  const response = await api(route, body);
  assert.equal(response.status, 201);
  const { feedbackId } = await response.json();
  assert.ok(feedbackId);
  assert.deepEqual(await (await api(route, body)).json(), { feedbackId });
  assert.equal((await api(route, { ...body, category: 'other' })).status, 409);
  assert.equal((await api(route, { ...body, inputMessageId: 'fake' })).status, 400);
  const trace = await (await get(feedbackId)).json();
  assert.equal(trace.conversationId, conversationId);
  assert.equal(trace.runId, snapshot.runId);
  assert.equal(trace.inputMessageId, snapshot.inputMessageId);
  assert.equal(trace.outputMessageId, snapshot.outputMessageId);
  assert.equal(trace.category, body.category);
  assert.equal(trace.correction, body.correction);
  assert.equal(trace.contexts.length, 2);
  assert.deepEqual(trace.models.map(m => [m.turn, m.attempt, m.deployment, m.revision, m.outcome]), [
    [1, 1, 'sample-fast', 'demo-v1', 'rate-limit'], [1, 2, 'sample-fast', 'demo-v1', 'success'],
    [2, 1, 'sample-fast', 'demo-v1', 'success'],
  ]);
  assert.deepEqual(trace.models.map(m => m.id), ledger.records().map(m => m.id));
  assert.equal(trace.models[2].usage.outputTokens, 8);
  assert.deepEqual(trace.tools.map(c => [c.turn, c.name, c.version, c.outcome]), [[1, 'device_query', '1', 'denied']]);
  assert.ok([...trace.tools, ...trace.models].every(c => c.durationMs >= 0));
  assert.doesNotMatch(JSON.stringify(trace), /alice|E002|模型原文/);
  permissions.pop();
  assert.equal((await get(feedbackId)).status, 403);
  assert.equal((await get('unknown')).status, 403);
});

test('反馈保留采纳的证据及原始版本，排除其他执行和正文', async t => {
  const { ask, api, get } = await fixture(t);
  await ask('E001 近期温度');
  const file = { fileId: 'sample-manual', versionId: 'v3' };
  const { path, snapshot } = await ask('E001 上限是多少？', { mode: 'selectedOnly', files: [file] });
  const [evidenceId] = snapshot.segments[0].evidenceIds;
  assert.ok(evidenceId);
  const { feedbackId } = await (await api(path + '/feedback', { category: 'citation', requestId: 'cite' })).json();
  const trace = await (await get(feedbackId)).json();
  assert.deepEqual(trace.evidence, [{ evidenceId, ...file }]);
  assert.deepEqual(trace.models.map(m => m.turn), [1, 2]);
  assert.deepEqual(trace.tools.map(c => [c.name, c.version]), [['readAlarmLimit', '1']]);
  assert.doesNotMatch(JSON.stringify(trace), /E001|75℃|设备手册/);
});

test('普通日志、指标与 SSE 不传递问题、工具参数、文件片段或访问凭据，普通用户无权查诊断', async t => {
  const { channel } = await import('node:diagnostics_channel');
  const logs = [], metrics = [];
  for (const [name, target] of [['nexus.ai.log', logs], ['nexus.ai.duration', metrics]]) {
    const sink = channel(name);
    const capture = record => target.push(record);
    sink.subscribe(capture);
    t.after(() => sink.unsubscribe(capture));
  }
  const token = 'MARKER_credential';
  const { ask, api, get } = await fixture(t, {
    session: async value => value === token ? { sub: 'MARKER_user', permissions: ['Assistant.Access'] } : null,
    tools: () => [{
      name: 'file_query', version: '7', description: '测试合成文件',
      parameters: { type: 'object', properties: { query: { type: 'string' } } },
      async execute(input) {
        assert.equal(input.query, 'MARKER_argument');
        return JSON.stringify({ status: 'success', data: { excerpt: 'MARKER_file' } });
      },
    }],
    async send({ parts }) {
      const last = parts.at(-1);
      if (last.kind === 'user') {
        assert.match(last.content, /MARKER_question/);
        return [{ id: 'MARKER_id', name: 'file_query', args: { query: 'MARKER_argument' } }];
      }
      assert.match(last.content, /MARKER_file/);
      return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
    },
  });
  const { path, events, snapshot } = await ask('MARKER_question', undefined, token);
  const { feedbackId } = await (await api(path + '/feedback', { ...body, correction: 'MARKER_correction' }, token)).json();
  assert.ok(feedbackId);
  const denied = await get(feedbackId, token);
  assert.equal(denied.status, 403);
  assert.equal((await api('feedback/' + feedbackId, undefined, token)).status, 404);
  assert.deepEqual(logs.map(log => log.stage), ['model', 'tool', 'model']);
  assert.deepEqual(metrics.map(m => m.stage), ['model', 'tool', 'model']);
  assert.doesNotMatch(JSON.stringify([events, logs, metrics, await denied.text()]), /MARKER_/);
  assert.ok(!JSON.stringify(metrics).includes(snapshot.runId));
});

test('交付部分结果后可分辨下一轮因额度停止与实际模型失败', async t => {
  const { ask, api, get } = await fixture(t, {
    ledger: createModelLedger({ perRun: { requestsPerMinute: 1 } }),
  });
  const { path } = await ask('E001 近期设备数据与手册');
  const { feedbackId } = await (await api(path + '/feedback', body)).json();
  const trace = await (await get(feedbackId)).json();
  assert.equal(trace.models.length, 1);
  assert.equal(trace.tools[0].outcome, 'partial');
  assert.equal(trace.stopReason, 'model_limit');
});
