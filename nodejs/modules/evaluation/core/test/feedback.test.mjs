import assert from 'node:assert/strict';
import test from 'node:test';
import { createFeedbackStore } from '@nexus/evaluation-core';

test('反馈按回答和请求去重，拒绝伪造执行信息、未知类别和无效修正', () => {
  const feedback = createFeedbackStore();
  const trace = { runId: 'run', outputMessageId: 'answer', inputMessageId: 'question',
    conversationId: 'chat', assistantId: 'general', evidence: [], models: [], tools: [], contexts: [] };
  const body = { requestId: 'original', category: 'citation', correction: '请核对第三行。' };
  const accepted = feedback.submit(trace, body);
  assert.ok(accepted.feedbackId);
  assert.deepEqual(feedback.submit(trace, body), accepted);
  assert.equal(feedback.submit(trace, { ...body, category: 'other' }), 'conflict');
  for (const change of [{ category: 'nonsense' }, { runId: 'stolen' }, { correction: 'x'.repeat(1001) },
    { correction: {} }, { correction: ' ' }, { requestId: '' }]) {
    assert.equal(feedback.submit(trace, { ...body, ...change }), 'invalid');
  }
  const reader = { sub: 'operator', permissions: ['AiAdmin.Access', 'AiAdmin.Feedback.Read'] };
  assert.equal(feedback.diagnose({ ...reader, permissions: ['AiAdmin.Feedback.Read'] }, accepted.feedbackId), 'forbidden');
  const result = feedback.diagnose(reader, accepted.feedbackId);
  assert.equal(result.correction, body.correction);
  result.evidence.push('tampered');
  assert.deepEqual(feedback.diagnose(reader, accepted.feedbackId).evidence, []);
});

test('比较保留缺测、失败和零费用的区别，到期时不交付部分结果', async () => {
  let now = 1;
  const store = createFeedbackStore(() => now);
  const reader = { sub: 'admin', permissions: ['AiAdmin.Access', 'AiAdmin.Feedback.Read', 'AiAdmin.Feedback.Review'] };
  const source = { evidenceId: 'ref', fileId: 'sample-manual', versionId: 'v3', line: 3 };
  const { feedbackId } = store.submit({ runId: 'run', outputMessageId: 'answer', evidence: [source] },
    { requestId: 'report', category: 'citation' }, { ...source, code: 'E001', celsius: 75 });
  const { revision } = store.review(reader, feedbackId, { runId: 'run', evidenceId: 'ref', verified: true,
    origin: 'redacted', expectedCelsius: 75, maxAttempts: 2, expiresAt: 10 });
  const body = { samples: [{ feedbackId, revision }], repetitions: 2 };
  const replay = async (sample, model) => {
    const runId = crypto.randomUUID();
    return {
      runId, model, tools: [{ name: 'readAlarmLimit', version: '1' }], totalMs: 8,
      attempts: [{ deployment: model, revision: 'v1', outcome: 'success', costSource: 'unknown' }],
      claims: [{ kind: 'fact', text: sample.expected.text, evidenceIds: ['ref'] }],
      sources: [{ ...source, runId }],
    };
  };
  const { baseline, candidate, delta } = await store.compare(reader, body, async (sample, model) => {
    const actual = await replay(sample, model);
    if (model === 'deep') {
      Object.assign(actual.attempts[0], { usage: { inputTokens: 2, outputTokens: 1 }, costSource: 'actual', costMicros: 0 });
      actual.firstSegmentMs = 0;
    }
    return actual;
  });
  assert.equal(baseline.unknownCosts, 2);
  assert.equal(baseline.missingUsage, 2);
  assert.equal(baseline.missingFirstSegments, 2);
  for (const key of ['firstSegmentP50Ms', 'firstSegmentP95Ms', 'inputTokens', 'outputTokens', 'costPerSuccessMicros']) {
    assert.equal(baseline.metrics[key], null);
    assert.equal(delta[key], null);
  }
  assert.equal(candidate.metrics.costPerSuccessMicros, 0);
  assert.equal(candidate.metrics.firstSegmentP50Ms, 0);
  const failure = await store.compare(reader, body, async (sample, model) => ({
    ...await replay(sample, model), attempts: [], claims: [], sources: [], stopReason: 'unavailable',
  }));
  assert.equal(failure.candidate.metrics.inputTokens, null);
  assert.equal(failure.candidate.metrics.costPerSuccessMicros, null);
  assert.equal(failure.candidate.metrics.citationAccuracy, null);
  assert.equal(failure.candidate.metrics.completionRate, 0);
  assert.equal(await store.compare(reader, body, async (...args) => {
    now = 10;
    return replay(...args);
  }), undefined);
});
