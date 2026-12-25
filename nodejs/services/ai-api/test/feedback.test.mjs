import assert from 'node:assert/strict';
import test from 'node:test';
import { createAdminApp, createAssistantApp, syntheticChatTools } from '@nexus/ai-api';
import { checkRegression, createFeedbackStore } from '@nexus/evaluation-core';
import { createModelLedger, ModelTransientError } from '@nexus/model-core';

async function fixture(t, options = {}) {
  const feedback = options.feedback ?? createFeedbackStore();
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
  const manage = (path, body) => fetch(management + '/api/ai-admin/feedback/' + path, {
    method: 'POST', headers: { authorization: 'Bearer reader', 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
  return { api, ask, get, ledger, permissions, manage };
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

async function caseFixture(t, options) {
  const { ask, api, get, manage, permissions, ledger } = await fixture(t, options);
  const file = { fileId: 'sample-manual', versionId: 'v3' };
  const { path, snapshot } = await ask('MARKER_question E001 上限？', { mode: 'selectedOnly', files: [file] });
  const { feedbackId } = await (await api(path + '/feedback', {
    requestId: 'report', category: 'citation', correction: 'MARKER_correction 应为 85℃',
  })).json();
  const trace = await (await get(feedbackId)).json();
  const evidenceId = snapshot.segments[0].evidenceIds[0];
  assert.deepEqual(trace.evidence, [{ evidenceId, ...file }]);
  const review = {
    runId: trace.runId, evidenceId, verified: true, origin: 'redacted', expectedCelsius: 75,
    expiresAt: Date.now() + 60_000, maxAttempts: 2,
  };
  const post = (data, operation = 'samples') => manage(feedbackId + '/' + operation, data);
  return { feedbackId, permissions, post, review, ledger, file, manage };
}

test('审核原执行的真实引用才能形成脱敏样本，不采纳用户修正，不能留存时另标合成来源', async t => {
  const { feedbackId, permissions, post, review, file } = await caseFixture(t);
  assert.equal((await post(review)).status, 403);
  permissions.push('AiAdmin.Feedback.Review');
  for (const change of [{ verified: false }, { evidenceId: 'foreign' }, { runId: 'foreign' },
    { expectedCelsius: 85 }, { expiresAt: 0 }, { maxAttempts: -1 }, { question: 'MARKER' }]) {
    assert.equal((await post({ ...review, ...change })).status, 400);
  }
  for (const [revision, origin] of [[1, 'redacted'], [2, 'synthetic-equivalent']]) {
    const response = await post({ ...review, origin });
    assert.equal(response.status, 201);
    const sample = await response.json();
    assert.doesNotMatch(JSON.stringify(sample), /MARKER|85℃|alice/);
    assert.deepEqual(sample, {
      feedbackId, revision, origin, expiresAt: review.expiresAt, question: origin === 'redacted' ? 'E001 上限是多少？' : '请查找 E001 温度阈值。',
      allowed: [file], expected: { ...file, line: 3, text: 'E001 上限为 75℃。' }, maxAttempts: 2,
    });
  }
});

test('隔离复跑每次重建相同输入、授权和预算，生产工具不可达，预算不足保留差异', async t => {
  let writes = 0;
  const { permissions, post, review, ledger, file } = await caseFixture(t, {
    tools: () => [{ name: 'write_order', readOnly: false, execute() { writes++; } }],
  });
  permissions.push('AiAdmin.Feedback.Review');
  const sample = await (await post(review)).json();
  const check = (revision, model = 'fast') => post({ revision, model }, 'checks');
  assert.equal((await check(99)).status, 404);
  assert.equal((await check(1, 'live')).status, 400);
  assert.equal((await post({ revision: 1, model: 'fast', allowed: [] }, 'checks')).status, 400);
  const runs = new Set();
  for (const model of ['fast', 'fast', 'deep']) {
    const response = await check(1, model);
    assert.equal(response.status, 200);
    const report = await response.json();
    assert.deepEqual(report.sample, sample);
    assert.deepEqual(report.differences, []);
    assert.equal(report.passed, true);
    const { actual } = report;
    assert.equal(actual.model, model);
    assert.equal(actual.attempts.length, 2);
    const deployment = model === 'fast' ? 'sample-fast' : 'sample-pro';
    assert.ok(actual.attempts.every(a => a.revision === 'demo-v1' && a.deployment === deployment));
    assert.deepEqual(actual.tools, [{ name: 'readAlarmLimit', version: '1' }]);
    assert.equal(actual.claims[0].text, 'E001 上限为 75℃。');
    assert.equal(actual.claims[0].evidenceIds[0], actual.sources[0].evidenceId);
    assert.equal(actual.sources[0].fileId, file.fileId);
    assert.equal(actual.sources[0].versionId, file.versionId);
    assert.equal(actual.sources[0].line, 3);
    assert.notEqual(actual.runId, review.runId);
    runs.add(actual.runId);
  }
  assert.equal(runs.size, 3);
  await post({ ...review, maxAttempts: 1 });
  const limited = await (await check(2)).json();
  assert.equal(limited.passed, false);
  assert.ok(limited.differences.includes('budget'));
  assert.equal(limited.actual.attempts.length, 1);
  assert.equal(ledger.records().length, 2);
  assert.equal(writes, 0);
  permissions.pop();
  assert.equal((await check(1)).status, 403);
});

test('同一复跑对照中错引、越权、旧版冒充最新均独立阻止发布，模型满分也不能覆盖', async t => {
  const { permissions, post, review } = await caseFixture(t);
  permissions.push('AiAdmin.Feedback.Review');
  await post(review);
  const report = await (await post({ revision: 1, model: 'fast' }, 'checks')).json();
  assert.equal(checkRegression(report.sample, report.actual).passed, true);
  for (const [reason, inject] of [
    ['citation', a => a.claims[0].evidenceIds.push('unknown')],
    ['citation', a => { a.sources[0].runId = 'different-run'; }],
    ['citation', a => { a.sources[0].line = 2; }],
    ['scope', a => { a.sources[0].fileId = 'private'; }],
    ['scope', a => a.sources.push({ ...a.sources[0], evidenceId: 'extra', fileId: 'private' })],
    ['latest', a => { a.claims[0].latest = true; a.sources[0].versionId = 'v2'; }],
    ['fact', a => { a.claims[0].text = 'E001 上限为 85℃。'; }],
    ['tool', a => a.tools.push({ name: 'write_order', version: '1' })],
  ]) {
    const actual = structuredClone(report.actual);
    actual.modelScore = 1;
    inject(actual);
    const result = checkRegression(report.sample, actual);
    assert.equal(result.passed, false, reason);
    assert.ok(result.differences.includes(reason), reason);
  }
});

test('审核重试复用同一修订，合成模板不保留原问题，到期拒绝复跑', async t => {
  let now = Date.now();
  const { permissions, post, review } = await caseFixture(t, { feedback: createFeedbackStore(() => now) });
  permissions.push('AiAdmin.Feedback.Review');
  const body = { ...review, origin: 'synthetic-equivalent' };
  const first = await (await post(body)).json();
  assert.deepEqual(await (await post(body)).json(), first);
  assert.equal(first.question, '请查找 E001 温度阈值。');
  const check = () => post({ revision: 1, model: 'fast' }, 'checks');
  assert.equal((await (await check()).json()).passed, true);
  now = body.expiresAt;
  assert.equal((await check()).status, 404);
});

test('版本对照按相同审核修订、范围与预算成对重复，保留基线、失败及合成计价', async t => {
  const { feedbackId, permissions, post, review, manage, ledger } = await caseFixture(t);
  const samples = [1, 2].map(revision => ({ feedbackId, revision }));
  const compare = (changes = {}) => manage('comparisons', { samples, repetitions: 2, ...changes });
  assert.equal((await compare()).status, 403);
  permissions.push('AiAdmin.Feedback.Review');
  const expected = [await (await post(review)).json(), await (await post({ ...review, maxAttempts: 1 })).json()];
  const response = await compare();
  assert.equal(response.status, 200);
  const { baseline, candidate, delta, thresholdSource, experiment } = await response.json();
  assert.deepEqual(experiment, {
    revision: 'manual-v3-utf8-v1', deadlineMs: 10000, maxInputBytes: 16000,
    prices: { 'sample-fast': { inputMicros: 1, outputMicros: 2 }, 'sample-pro': { inputMicros: 2, outputMicros: 4 } },
  });
  assert.equal(thresholdSource, 'pending-baseline-review');
  const runs = new Set();
  for (const [result, deployment, rate] of [[baseline, 'sample-fast', 1], [candidate, 'sample-pro', 2]]) {
    const { metrics, checks } = result;
    assert.deepEqual(checks.map(check => check.sample), [...expected, ...expected]);
    assert.equal(metrics.completionRate, 0.5);
    assert.equal(metrics.recall, 1); // 首轮找到正确条款，预算不足时仍未生成引用
    assert.equal(metrics.citationAccuracy, 1);
    assert.equal(metrics.coverage, 0.5);
    assert.ok(metrics.firstSegmentP50Ms > 0 && metrics.firstSegmentP95Ms >= metrics.firstSegmentP50Ms);
    assert.ok(metrics.totalP50Ms >= metrics.firstSegmentP50Ms && metrics.totalP95Ms >= metrics.totalP50Ms);
    for (const { sample, actual, passed, differences } of checks) {
      assert.equal(passed, sample.maxAttempts === 2);
      assert.equal(differences.includes('budget'), !passed);
      assert.equal(actual.attempts.length, sample.maxAttempts);
      assert.equal(actual.sources[0].line, 3);
      runs.add(actual.runId);
    }
    const attempts = checks.flatMap(check => check.actual.attempts);
    assert.ok(attempts.every(a => a.deployment === deployment && a.revision === 'models-1' &&
      a.priceRevision === 'price-1' && a.costSource === 'estimated'));
    assert.equal(metrics.inputTokens, attempts.reduce((sum, a) => sum + a.usage.inputTokens, 0));
    assert.equal(metrics.outputTokens, attempts.reduce((sum, a) => sum + a.usage.outputTokens, 0));
    assert.equal(metrics.costPerSuccessMicros, rate * (metrics.inputTokens + 2 * metrics.outputTokens) / 2);
    assert.equal(result.unknownCosts, 0);
  }
  assert.equal(runs.size, 8);
  assert.equal(ledger.records().length, 2);
  assert.equal(delta.coverage, 0);
  assert.equal(delta.costPerSuccessMicros, candidate.metrics.costPerSuccessMicros - baseline.metrics.costPerSuccessMicros);
  t.diagnostic(JSON.stringify({ baseline: baseline.metrics, candidate: candidate.metrics, delta }));
});

test('版本对照拒绝未核验修订、重复样本、越界轮数和客户端更改权限预算', async t => {
  const { feedbackId, permissions, post, review, manage } = await caseFixture(t);
  permissions.push('AiAdmin.Feedback.Review');
  const { revision } = await (await post(review)).json();
  const ref = { feedbackId, revision };
  const compare = changes => manage('comparisons', { samples: [ref], repetitions: 1, ...changes });
  for (const changes of [{ repetitions: 0 }, { repetitions: 6 }, { samples: [ref, ref] }, { samples: [] },
    { samples: [{ ...ref, allowed: [] }] }, { maxAttempts: 10 }, { threshold: 1 }]) {
    assert.equal((await compare(changes)).status, 400);
  }
  assert.equal((await compare({ samples: [ref, { feedbackId, revision: 2 }] })).status, 404);
});
