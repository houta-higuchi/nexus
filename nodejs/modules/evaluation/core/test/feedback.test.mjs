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
